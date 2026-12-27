using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;

namespace Highlr;

/// <summary>A stream that's asked for: where to, its game, and how it's made. All but where it goes can change while it's on.</summary>
public sealed record Cast(string Server, string Key, Game Game, Setup Setup);

/// <summary>
/// How the stream goes: its game, how long it's on, what goes out now, the frames lost of all since it (re)connected, whether
/// it's connecting again; the seconds before it stops, once its game is closed; what OBS couldn't do of what was asked.
/// </summary>
public sealed record Live(string Game, double Seconds, double Kbps, long Dropped, long Frames, bool Reconnecting, double? Closing = null, string Trouble = "");

/// <summary>
/// A stream that's on, in words, for another version of the app to go on with (<see cref="Streamer.GoOnAsync"/>): each has types of its own. A newer one reads
/// what this one wrote.
/// </summary>
internal sealed record SoFar(Cast Cast, Live Live, long Began, long Bytes, int Quality, Seen Seen, Closing Closing, bool Shown);

/// <summary>A stream, from its start to its end: OBS in the tray, watched over the line to it.</summary>
public sealed class Streamer(ObsFolder obs, Site site, Func<bool, List<Window>> windows)
{
    private static readonly TimeSpan ToStream = TimeSpan.FromSeconds(20), ToClose = TimeSpan.FromSeconds(10);

    private Together together = new();
    private Closing closing = new();
    private Follower follower = new(_ => null);
    private Scene scene = new(site);
    private Cast? cast;
    private Process? process;
    private ObsLink? link;
    private Task watching = Task.CompletedTask;
    private long began; // by the clock of Stopwatch
    private long bytes; // sent, by OBS's last word
    private int quality; // kbit/s, as OBS knows it
    private string closed = "";
    private bool stopping, leaving;

    /// <summary>The game a window in front shows someone playing, where the stream may go over to it: none unless this says so.</summary>
    public Func<Window, Game?> Follows { get; init; } = _ => null;

    /// <summary>How loud everything on the stream is (<see cref="ObsLink.Heard"/>).</summary>
    public event Action<Dictionary<string, double>>? Heard;

    /// <summary>It's on (true), or over.</summary>
    public event Action<bool>? Went;

    /// <summary>It went over to another game.</summary>
    public event Action<Cast>? Switched;

    /// <summary>Its game was closed: it stops soon, unless that comes back, or it's kept on (<see cref="KeepOn"/>).</summary>
    public event Action? GameClosed;

    /// <summary>How it goes, all zero while it starts; null while there's none.</summary>
    public Live? Now { get; private set; }

    /// <summary>How it's made now, of the game it's on; null while there's none.</summary>
    public Setup? Setup => Now is null ? null : cast!.Setup with { Game = cast.Game.Name };

    /// <summary>Whether one starts: OBS isn't streaming yet.</summary>
    public bool Starting => Now is not null && watching.IsCompleted;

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

        (cast, closing, follower, scene) = (wanted, new Closing(), new Follower(Follows), new Scene(site));
        (Now, bytes, quality) = (new Live(wanted.Game.Name, 0, 0, 0, 0, false), long.MaxValue, wanted.Setup.Picture.Kbps);
        (Error, closed, stopping) = ("", "", false);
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
                    began = Stopwatch.GetTimestamp();
                    Went?.Invoke(true);
                    Watch();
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
        (cast, Now) = (cast with { Game = game, Setup = setup with { Picture = picture } }, Now with { Game = game.Name });
        if (!Starting)
        {
            _ = link!.SceneAsync(scene.Of(cast.Setup, game, windows(false))); // at once: a microphone that's muted is. The rest is WatchAsync's
        }

        if (other)
        {
            Switched?.Invoke(cast);
        }
    }

    /// <summary>Stops it. OBS is ended if it doesn't, so nobody stays live.</summary>
    public async Task StopAsync()
    {
        if (!stopping)
        {
            stopping = true;
            _ = EndLaterAsync(process);
        }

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

    /// <summary>Lets go of the stream that's on, if there's one, for another version of the app to go on with: OBS doesn't notice.</summary>
    public async Task LetGoAsync(Dictionary<string, object> all)
    {
        leaving = true;
        await watching;
        leaving = false;
        all["error"] = Error;
        if (Now is { } live)
        {
            all["stream"] = JsonSerializer.Serialize(new SoFar(cast!, live, began, bytes, quality, scene.Seen, closing, follower.Shown), MainWindow.Json);
            (all["obs"], all["pipe"], all["hears"], all["job"]) = (process!, link!.Pipe, link.Hears, together.Job);
            (process, link, Now) = (null, null, null);
        }
    }

    /// <summary>
    /// Goes on with what another version let go of, as far as hearing OBS once and answering it: when that goes wrong this has no stream, and OBS streams on. Then
    /// <see cref="Watch"/> does the rest.
    /// </summary>
    public async Task GoOnAsync(IReadOnlyDictionary<string, object> all)
    {
        Error = (string)all["error"];
        if (!all.TryGetValue("stream", out var words))
        {
            return;
        }

        var so = JsonSerializer.Deserialize<SoFar>((string)words, MainWindow.Json)!;
        (cast, began, bytes, quality, closing, stopping) = (so.Cast, so.Began, so.Bytes, so.Quality, so.Closing, false);
        (follower, scene) = (new Follower(Follows) { Shown = so.Shown }, new Scene(site) { Seen = so.Seen });
        (process, link, together) = ((Process)all["obs"], LinkOf(new ObsLink((NamedPipeServerStream)all["pipe"], (StreamReader)all["hears"])), new Together((nint)all["job"]));
        Now = so.Live;
        try
        {
            if (await link.NextAsync() is { On: true } now)
            {
                await PassAsync(now);
            }
        }
        catch
        {
            (process, link, Now) = (null, null, null);
            throw;
        }
    }

    /// <summary>Watches the stream that's on, to its end or until it's let go of.</summary>
    public void Watch() => watching = Now is null ? Task.CompletedTask : WatchAsync();

    private static async Task EndLaterAsync(Process? obs)
    {
        await Task.Delay(ToClose);
        try
        {
            obs?.Kill(true);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            // it's closed, as it should be
        }
    }

    /// <summary>What a program or a line that goes away throws.</summary>
    private static bool Expected(Exception e) =>
        e is IOException or InvalidOperationException or OperationCanceledException or TimeoutException or UnauthorizedAccessException or Win32Exception;

    /// <summary>OBS started with that encoder: whether a stream came out of it.</summary>
    private async Task<bool> TryAsync(Encoder encoder)
    {
        link = LinkOf(new ObsLink());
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
        Stopwatch? since = null; // from OBS's first word: beside a game that starts too, it may take long to load
        while (!stopping && await link.NextAsync() is { } now && (since ??= Stopwatch.StartNew()).Elapsed < ToStream)
        {
            await link.SceneAsync(scene.Of(cast!.Setup, cast.Game, windows(false)));
            if (now is { On: true, Frames: > 0 })
            {
                return true;
            }
        }

        return false;
    }

    private ObsLink LinkOf(ObsLink one)
    {
        one.Heard += loudest => Heard?.Invoke(loudest);
        return one;
    }

    private async Task WatchAsync()
    {
        try
        {
            Status? now;
            while ((now = await link!.NextAsync()) is { On: true })
            {
                await PassAsync(now);
                if (leaving && !stopping)
                {
                    return;
                }
            }

            Error = stopping ? closed : now is null ? "OBS closed by itself." : "The stream was cut off: check your internet connection, then go live again.";
        }
        catch (Exception e) when (Expected(e))
        {
            Error = stopping ? "" : "OBS closed by itself.";
        }

        Went?.Invoke(false);
        await CloseAsync();
        Now = null;
    }

    /// <summary>Half a second of it: how it goes, for the page, and what OBS is to do otherwise.</summary>
    private async Task PassAsync(Status now)
    {
        var (before, seconds) = (Now!, Stopwatch.GetElapsedTime(began).TotalSeconds);
        // sent since it last said so: it counts from 0 again when it connected again
        var kbps = Math.Max(0, now.Bytes - bytes) * 8 / 1000 / (seconds - before.Seconds);
        bytes = now.Bytes;
        var open = windows(false);
        if (follower.Look(cast!.Game, open, cast.Setup.Follow) is { } other)
        {
            Change(other, cast.Setup);
        }

        var left = closing.Look(cast.Game, open, TimeSpan.FromSeconds(seconds), cast.Setup.Closing);
        Now = new Live(cast.Game.Name, seconds, kbps, now.Dropped, now.Frames, now.Reconnecting, left?.TotalSeconds, link!.Trouble);
        if (left <= TimeSpan.Zero && !stopping)
        {
            closed = $"{cast.Game.Name} was closed, so your stream stopped.";
            await StopAsync();
        }
        else if (left is not null && before.Closing is null)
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
        ObsSettings.Forget(obs.Path);
    }
}
