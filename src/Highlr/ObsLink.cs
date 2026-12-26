using System.Globalization;
using System.IO.Pipes;
using System.Text;

namespace Highlr;

/// <summary>What OBS says of the stream: whether it's on, or connecting again; the bytes sent, the frames lost and those in all since it (re)connected.</summary>
public sealed record Status(bool On, bool Reconnecting, long Bytes, long Dropped, long Frames);

/// <summary>
/// The line to an OBS: the app's script in it (highlr.lua) says how the stream goes twice a second, how loud the microphone is on it 20 times a
/// second, and does what it's told.
/// </summary>
public sealed class ObsLink : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(40);

    private readonly NamedPipeServerStream pipe;
    private readonly StreamReader hears;

    /// <summary>Opens it, for an OBS to come.</summary>
    public ObsLink()
    {
        // room for what OBS says while the app is busy: it never waits
        pipe = new(Name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 1 << 16, 1 << 16);
        hears = new StreamReader(pipe);
    }

    /// <summary>The loudest sample the stream got of the microphone, 20 times a second: 1 is as loud as can be, 0 nothing, or muted.</summary>
    public event Action<double>? Heard;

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

            var line = await hears.ReadLineAsync(soon.Token);
            for (; line?.Split(' ') is ["mic", var loudest]; line = await hears.ReadLineAsync(soon.Token))
            {
                Heard?.Invoke(double.Parse(loudest, CultureInfo.InvariantCulture) / 100_000);
            }

            return line?.Split(' ') is [var on, var again, .. var counts]
                && counts.Select(count => long.Parse(count, CultureInfo.InvariantCulture)).ToArray() is [var bytes, var dropped, var frames]
                ? new Status(on == "1", again == "1", bytes, dropped, frames)
                : null;
        }
        catch (OperationCanceledException e)
        {
            throw new TimeoutException("OBS started, but doesn't answer.", e);
        }
    }

    /// <summary>Stops the stream.</summary>
    public Task StopAsync() => SayAsync("stop");

    /// <summary>Makes the microphone louder by so many dB.</summary>
    public Task LouderAsync(double gain) => SayAsync(string.Create(CultureInfo.InvariantCulture, $"gain {gain}"));

    /// <summary>Has the stream sound and look as it's wanted now, instead of as it was.</summary>
    public async Task ChangeAsync(Cast was, Cast now)
    {
        if (now.Muted != was.Muted)
        {
            await SayAsync($"muted {(now.Muted ? 1 : 0)}");
        }

        if (now.Microphone != was.Microphone)
        {
            await SayAsync($"mic {now.Microphone.Id}");
        }

        if (now.Gain != was.Gain)
        {
            await LouderAsync(now.Gain);
        }

        if (now.Even != was.Even)
        {
            await SayAsync($"even {(now.Even ? Evener.Order : "")}");
        }

        if (now.Quieter != was.Quieter)
        {
            await SayAsync(string.Create(CultureInfo.InvariantCulture, $"quieter {now.Quieter}"));
        }

        if (now.Quality != was.Quality)
        {
            await SayAsync(string.Create(CultureInfo.InvariantCulture, $"quality {now.Quality}"));
        }
    }

    /// <summary>Has the mouse's cursor on the game's picture, or not.</summary>
    public Task CursorAsync(bool shown) => SayAsync($"cursor {(shown ? 1 : 0)}");

    /// <summary>Has it capture another window, and its sound.</summary>
    public Task CaptureAsync(Window window) => SayAsync($"window {Line(window)}");

    /// <summary>Has Discord's sound on the stream too, by its window; without one, not any more.</summary>
    public Task DiscordAsync(Window? window) => SayAsync($"discord {(window is null ? "" : Line(window))}");

    /// <inheritdoc/>
    public void Dispose() => pipe.Dispose();

    private static string Line(Window window) => window.ForObs.ReplaceLineEndings(" ");

    private async Task SayAsync(string line) => await pipe.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"));
}
