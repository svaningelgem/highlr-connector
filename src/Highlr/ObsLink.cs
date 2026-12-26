using System.Globalization;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Highlr;

/// <summary>What OBS says of the stream: whether it's on, or connecting again; the bytes sent, the frames lost and those in all since it (re)connected.</summary>
public sealed record Status(bool On, bool Reconnecting, long Bytes, long Dropped, long Frames);

/// <summary>
/// The line to an OBS: the app's script in it (highlr.lua) says how the stream goes twice a second, how loud everything on it is 20 times a second, and
/// makes the scene what it's told.
/// </summary>
public sealed class ObsLink : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(40);

    private readonly NamedPipeServerStream pipe;
    private readonly StreamReader hears;
    private string scene = "";

    /// <summary>Opens it, for an OBS to come.</summary>
    public ObsLink()
    {
        // room for what OBS says while the app is busy: it never waits
        pipe = new(Name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 1 << 16, 1 << 16);
        hears = new StreamReader(pipe);
    }

    /// <summary>The loudest sample the stream got of each source, by its name, 20 times a second: 1 is as loud as can be, 0 nothing, or muted.</summary>
    public event Action<Dictionary<string, double>>? Heard;

    /// <summary>What OBS couldn't do of the last scene; "" when it could all.</summary>
    public string Trouble { get; private set; } = "";

    /// <summary>The pipe's name, for the script.</summary>
    public string Name { get; } = $"highlr-{Guid.NewGuid():N}";

    /// <summary>The next it says of the stream; null once OBS is gone. TimeoutException if it doesn't come, or hangs.</summary>
    public async Task<Status?> NextAsync()
    {
        using var soon = new CancellationTokenSource(Patience);
        try
        {
            if (!pipe.IsConnected)
            {
                await pipe.WaitForConnectionAsync(soon.Token);
            }

            while (await hears.ReadLineAsync(soon.Token) is { } line)
            {
                switch (line.Split(' ', 2))
                {
                    case ["loud", var samples]:
                        Heard?.Invoke(JsonSerializer.Deserialize<Dictionary<string, double>>(samples)!.ToDictionary(one => one.Key, one => one.Value / 100_000));
                        break;
                    case ["wrong", var what]:
                        Trouble = what;
                        break;
                    default:
                        var said = line.Split(' ').Select(part => long.Parse(part, CultureInfo.InvariantCulture)).ToArray();
                        return said is [var on, var again, var bytes, var dropped, var frames] ? new Status(on == 1, again == 1, bytes, dropped, frames) : null;
                }
            }

            return null;
        }
        catch (OperationCanceledException e)
        {
            throw new TimeoutException("OBS started, but doesn't answer.", e);
        }
    }

    /// <summary>Stops the stream.</summary>
    public Task StopAsync() => SayAsync("stop");

    /// <summary>Has the scene as that says (<see cref="Scene.Of"/>), if it isn't already.</summary>
    public async Task SceneAsync(string wanted)
    {
        if (wanted != scene)
        {
            (scene, Trouble) = (wanted, "");
            await SayAsync($"scene {wanted}");
        }
    }

    /// <summary>Has the video made at another quality (kbit/s) from now on.</summary>
    public Task BitrateAsync(int kbps) => SayAsync(string.Create(CultureInfo.InvariantCulture, $"bitrate {kbps}"));

    /// <inheritdoc/>
    public void Dispose() => pipe.Dispose();

    private async Task SayAsync(string line) => await pipe.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"));
}
