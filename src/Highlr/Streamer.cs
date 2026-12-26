using System.ComponentModel;
using System.Diagnostics;

namespace Highlr;

/// <summary>A stream that's asked for: where to, its game, and how it's made. All but where it goes can change while it's on.</summary>
public sealed record Cast(string Server, string Key, Game Game, Setup Setup);

/// <summary>
/// How the stream goes: its game, how long it's on, what goes out now, the frames lost of all since it (re)connected, whether
/// it's connecting again; the seconds before it stops, once its game is closed; what OBS couldn't do of what was asked.
/// </summary>
public sealed record Live(string Game, double Seconds, double Kbps, long Dropped, long Frames, bool Reconnecting, double? Closing = null, string Trouble = "");

/// <summary>A stream, from its start to its end: OBS in the tray, watched over the line to it.</summary>
public sealed class Streamer(ObsFolder obs, Site site, Func<bool, List<Window>> windows)
{
    private static readonly TimeSpan ToStream = TimeSpan.FromSeconds(20), ToClose = TimeSpan.FromSeconds(10);

    private readonly Together together = new();
    private Closing closing = new();
    private Scene scene = new(site);
    private Cast? cast;
    private Process? process;
    private ObsLink? link;
    private bool stopping;

    /// <summary>The game a window in front shows someone playing, where the stream may go over to it: none unless this says so.</summary>
    public Func<Window, Game?> Follows { get; init; } = _ => null;

    /// <summary>How loud everything on the stream is (<see cref="ObsLink.Heard"/>).</summary>
    public event Action<Dictionary<string, double>>? Heard;

    /// <summary>It went over to another game.</summary>
    public event Action<Cast>? Switched;

    /// <summary>Its game was closed: it stops soon, unless that comes back, or it's kept on (<see cref="KeepOn"/>).</summary>
    public event Action? GameClosed;

    /// <summary>How it goes, all zero while it starts; null while there's none.</summary>
    public Live? Now { get; private set; }

    /// <summary>Why the last one ended, or didn't start; "" when it was stopped.</summary>
    public string Error { get; set; } = "";

    /// <summary>Whether a program can be heard on the stream that's on, though it has no window any more.</summary>
    public bool Hears(string program) => Now is not null && scene.Hears(program);

    /// <summary>Starts one, and its game if it isn't on yet: with the first of the PC's encoders that works.</summary>
    public async Task StartAsync(Cast wanted, IReadOnlyCollection<string> cards)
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

        (cast, closing, scene, Now, Error, stopping) = (wanted, new Closing(), new Scene(site), new Live(wanted.Game.Name, 0, 0, 0, 0, false), "", false);
        try
        {
            if (wanted.Game.Start.Length > 0 && wanted.Game.In(windows(false)) is null)
            {
                Process.Start(new ProcessStartInfo(wanted.Game.Start) { UseShellExecute = true });
            }

            foreach (var encoder in Encoder.For(cards))
            {
                if (await TryAsync(encoder))
                {
                    _ = WatchAsync(wanted.Setup.Picture.Kbps);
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

    /// <summary>Has the stream that's on made another way, or of another game: its window once it has one, the sound with it.</summary>
    public void Change(Game game, Setup setup)
    {
        if (Now is null)
        {
            return;
        }

        var (other, picture) = (cast!.Game != game, cast.Setup.Picture with { Kbps = setup.Picture.Kbps }); // the rest of it stays as it is, once it's on
        (cast, Now) = (cast with { Game = game, Setup = setup with { Picture = picture } }, Now with { Game = game.Name }); // OBS hears it in WatchAsync
        if (other)
        {
            Switched?.Invoke(cast);
        }
    }

    /// <summary>Stops it.</summary>
    public async Task StopAsync()
    {
        stopping = true;
        try
        {
            await (link?.StopAsync() ?? Task.CompletedTask);
        }
        catch (Exception e) when (Expected(e))
        {
            // OBS isn't there yet, or not any more: StartAsync and WatchAsync see it
        }
    }

    /// <summary>Goes on without the game that was closed.</summary>
    public void KeepOn() => closing.Keep();

    /// <summary>What a program or a line that goes away throws.</summary>
    private static bool Expected(Exception e) =>
        e is IOException or InvalidOperationException or OperationCanceledException or TimeoutException or UnauthorizedAccessException or Win32Exception;

    /// <summary>OBS started with that encoder: whether a stream came out of it.</summary>
    private async Task<bool> TryAsync(Encoder encoder)
    {
        link = new ObsLink();
        link.Heard += loudest => Heard?.Invoke(loudest);
        ObsSettings.Write(obs.Path, cast!, encoder, link.Name);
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
            await link.SceneAsync(scene.Of(cast!.Setup, cast.Game, windows(false)));
            if (now is { On: true, Frames: > 0 })
            {
                return true;
            }
        }

        return false;
    }

    private async Task WatchAsync(int quality)
    {
        try
        {
            var (follower, on, at, bytes, closed) = (new Follower(Follows), Stopwatch.StartNew(), TimeSpan.Zero, long.MaxValue, "");
            Status? now;
            while ((now = await link!.NextAsync()) is { On: true })
            {
                // sent since it last said so: it counts from 0 again when it connected again
                var (sent, taken) = (Math.Max(0, now.Bytes - bytes), on.Elapsed - at);
                (at, bytes) = (on.Elapsed, now.Bytes);
                var open = windows(false);
                if (follower.Look(cast!.Game, open, cast.Setup.Follow) is { } other)
                {
                    Change(other, cast.Setup);
                }

                var (left, waited) = (closing.Look(cast.Game, open, at, cast.Setup.Closing), Now?.Closing is not null);
                var kbps = sent * 8 / taken.TotalMilliseconds;
                Now = new Live(cast.Game.Name, at.TotalSeconds, kbps, now.Dropped, now.Frames, now.Reconnecting, left?.TotalSeconds, link.Trouble);
                if (left <= TimeSpan.Zero && !stopping)
                {
                    closed = $"{cast.Game.Name} was closed, so your stream stopped.";
                    await StopAsync();
                }
                else if (left is not null && !waited)
                {
                    GameClosed?.Invoke();
                }

                await link.SceneAsync(scene.Of(cast.Setup, cast.Game, open));
                if (cast.Setup.Picture.Kbps != quality)
                {
                    quality = cast.Setup.Picture.Kbps;
                    await link.BitrateAsync(quality);
                }
            }

            Error = stopping ? closed : now is null ? "OBS closed by itself." : "The stream was cut off: check your internet connection, then go live again.";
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
