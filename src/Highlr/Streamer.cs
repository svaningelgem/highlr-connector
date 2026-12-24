using System.ComponentModel;
using System.Diagnostics;

namespace Highlr;

/// <summary>How the stream goes: how long it's on, what goes out now, the frames lost of all since it (re)connected, whether it's connecting again.</summary>
public sealed record Live(double Seconds, double Kbps, long Dropped, long Frames, bool Reconnecting);

/// <summary>A stream, from its start to its end: OBS in the tray, watched over the line to it.</summary>
public sealed class Streamer(ObsFolder obs, Func<bool, List<Window>> windows)
{
    private static readonly TimeSpan ToStream = TimeSpan.FromSeconds(20), ToClose = TimeSpan.FromSeconds(10);

    private readonly Together together = new();
    private Process? process;
    private ObsLink? link;
    private string captured = "";
    private bool stopping;

    /// <summary>How it goes, all zero while it starts; null while there's none.</summary>
    public Live? Now { get; private set; }

    /// <summary>Why the last one ended, or didn't start; "" when it was stopped.</summary>
    public string Error { get; set; } = "";

    /// <summary>Starts one, and its game if it isn't on yet: with the first of the PC's encoders that works.</summary>
    public async Task StartAsync(Cast cast, IReadOnlyCollection<string> cards)
    {
        if (Now is not null)
        {
            return;
        }

        if (windows(true).Any(window => window.Exe.Equals(Path.GetFileName(obs.Exe), StringComparison.OrdinalIgnoreCase)))
        {
            Error = "Another OBS is open, and only one can capture the game: close that one first (its icon may be next to the clock).";
            return;
        }

        (Now, Error, stopping) = (new Live(0, 0, 0, 0, false), "", false);
        try
        {
            if (cast.Game.Start.Length > 0 && cast.Game.In(windows(false)) is null)
            {
                Process.Start(new ProcessStartInfo(cast.Game.Start) { UseShellExecute = true });
            }

            foreach (var encoder in Encoder.For(cards))
            {
                if (await TryAsync(cast, encoder))
                {
                    _ = WatchAsync(cast.Game);
                    return;
                }

                End();
                if (stopping)
                {
                    break;
                }
            }

            Error = stopping ? "" : "OBS started, but no stream came out of it. Is the internet connection up? Try again, or write to us.";
        }
        catch (Exception e) when (Expected(e))
        {
            Error = e.Message;
        }

        End();
        Now = null;
    }

    /// <summary>Stops it.</summary>
    public Task StopAsync()
    {
        stopping = true;
        return TellAsync(line => line.StopAsync());
    }

    /// <summary>The microphone louder by so many dB, on the stream that's on.</summary>
    public Task LouderAsync(double gain) => TellAsync(line => line.LouderAsync(gain));

    /// <summary>What a program or a line that goes away throws.</summary>
    private static bool Expected(Exception e) =>
        e is IOException or InvalidOperationException or OperationCanceledException or TimeoutException or UnauthorizedAccessException or Win32Exception;

    private async Task TellAsync(Func<ObsLink, Task> order)
    {
        try
        {
            await (link is { } line ? order(line) : Task.CompletedTask);
        }
        catch (Exception e) when (Expected(e))
        {
            // OBS isn't there yet, or not any more: StartAsync and WatchAsync see it
        }
    }

    /// <summary>OBS started with that encoder: whether a stream came out of it.</summary>
    private async Task<bool> TryAsync(Cast cast, Encoder encoder)
    {
        link = new ObsLink();
        ObsSettings.Write(obs.Path, cast, encoder, link.Name);
        captured = cast.Game.Exe;
        process = Process.Start(new ProcessStartInfo(obs.Exe)
        {
            WorkingDirectory = Path.GetDirectoryName(obs.Exe),
            ArgumentList =
            {
                "--portable", "--multi", "--minimize-to-tray", "--disable-updater", "--disable-missing-files-check", "--only-bundled-plugins",
                "--profile", ObsSettings.Name, "--collection", ObsSettings.Name, "--scene", ObsSettings.Name, "--startstreaming",
            },
        })!;
        together.Add(process);
        for (var since = Stopwatch.StartNew(); since.Elapsed < ToStream && !stopping && await link.NextAsync() is { } now;)
        {
            if (now is { On: true, Frames: > 0 })
            {
                return true;
            }
        }

        return false;
    }

    private async Task WatchAsync(Game game)
    {
        try
        {
            var (on, at, bytes) = (Stopwatch.StartNew(), TimeSpan.Zero, long.MaxValue);
            Status? now;
            while ((now = await link!.NextAsync()) is { On: true })
            {
                // sent since it last said so: it counts from 0 again when it connected again
                var (sent, taken) = (Math.Max(0, now.Bytes - bytes), on.Elapsed - at);
                (Now, at, bytes) = (new Live(on.Elapsed.TotalSeconds, sent * 8 / taken.TotalMilliseconds, now.Dropped, now.Frames, now.Reconnecting), on.Elapsed, now.Bytes);
                if (game.In(windows(false)) is { } window && !window.Exe.Equals(captured, StringComparison.OrdinalIgnoreCase))
                {
                    captured = window.Exe; // the game's here, or its launcher made place for it
                    await link.CaptureAsync(window);
                }
            }

            Error = stopping ? "" : now is null ? "OBS closed by itself." : "The stream was cut off: check your internet connection, then go live again.";
        }
        catch (Exception e) when (Expected(e))
        {
            Error = stopping ? "" : "OBS closed by itself.";
        }

        await CloseAsync();
        Now = null;
    }

    /// <summary>OBS closed as its own X does, so its icon leaves the tray; ended if it won't.</summary>
    private async Task CloseAsync()
    {
        foreach (var window in windows(true).Where(window => window.Process == process!.Id && window.Title.StartsWith("OBS ", StringComparison.Ordinal)))
        {
            Desktop.Close(window);
        }

        using var soon = new CancellationTokenSource(ToClose);
        await process!.WaitForExitAsync(soon.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        End();
    }

    private void End()
    {
        link?.Dispose();
        process?.Kill(true);
        process?.Dispose();
        (link, process) = (null, null);
    }
}
