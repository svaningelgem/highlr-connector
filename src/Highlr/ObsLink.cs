using System.Globalization;
using System.IO.Pipes;
using System.Text;

namespace Highlr;

/// <summary>What OBS says of the stream: whether it's on, or connecting again; the bytes sent, the frames lost and those in all since it (re)connected.</summary>
public sealed record Status(bool On, bool Reconnecting, long Bytes, long Dropped, long Frames);

/// <summary>The line to an OBS: the app's script in it (highlr.lua) says how the stream goes twice a second, and does what it's told.</summary>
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

    /// <summary>The pipe's name, for the script.</summary>
    public string Name { get; } = $"highlr-{Guid.NewGuid():N}";

    /// <summary>The next it says; null once OBS is gone. TimeoutException if it doesn't come, or hangs.</summary>
    public async Task<Status?> NextAsync()
    {
        using var soon = new CancellationTokenSource(Patience);
        try
        {
            if (!pipe.IsConnected)
            {
                await pipe.WaitForConnectionAsync(soon.Token);
            }

            return await hears.ReadLineAsync(soon.Token) is { } line && line.Split(' ') is [var on, var again, .. var counts]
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
