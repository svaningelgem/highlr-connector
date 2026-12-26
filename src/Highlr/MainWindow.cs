using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Highlr;

/// <summary>
/// The app's window: the Highlr site, logged in to the player's account, and what its Go live tab needs from this PC.
///
/// The page and the app talk through the browser in the window (WebView2): each second the page hears how things are here
/// (<see cref="State"/>), and how loud the microphone is more often (<see cref="Level"/>); it says what to stream, when to stop
/// and how loud the microphone goes (<see cref="Said"/>). The site itself hears when the stream goes over to another game: any
/// page may be open then. Only a platform's login and a payment open in the player's browser; from a login it comes back here
/// (<see cref="WayBack"/>).
/// </summary>
internal sealed class MainWindow : Form
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly HttpClient Http = new() { DefaultRequestHeaders = { { "User-Agent", "highlr-connector" } } };
    private static readonly TimeSpan Attention = TimeSpan.FromSeconds(10);

    private readonly Site site;
    private readonly System.Windows.Forms.Timer second = new() { Interval = 1000 };
    private readonly ObsFolder obs = new(Program.Home, ObsBuild.Current);
    private readonly Streamer streamer;
    private readonly WayBack wayBack = new();
    private WebView2 browser = new();
    private Settings settings = Settings.Load(Program.Home);
    private List<Game> games = Library.Here.Games();
    private double percent;
    private string obsError = "", connecting = "";
    private bool looking, listening, away;
    private (string Microphone, DateTime Until) listens; // to that one, so long, unless the page asks again
    private FormWindowState before;

    /// <summary>A window on that site.</summary>
    public MainWindow(Site site)
    {
        this.site = site;
        streamer = new Streamer(obs, Desktop.Windows) { Follows = Follows, Discord = settings.Discord };
        streamer.Switched += async cast => await TellAsync(cast);
        streamer.Heard += loudest => Tell(Level.Of(loudest));
        streamer.GameClosed += () =>
        {
            if (browser.Source?.AbsoluteUri != site.Live)
            {
                browser.CoreWebView2?.Navigate(site.Live); // the page that says so
            }

            ComeUp();
        };
        wayBack.Connected += word => BeginInvoke(() => Take(word));
        Text = "Highlr";
        using var icon = typeof(MainWindow).Assembly.GetManifestResourceStream("highlr.ico")!;
        Icon = new Icon(icon);
        (ClientSize, MinimumSize, BackColor) = (new Size(1100, 860), new Size(720, 600), Color.FromArgb(13, 14, 20));
        StartPosition = FormStartPosition.CenterScreen;
        second.Tick += async (_, _) => await LookAsync();
        Activated += (_, _) => Back();
        Load += async (_, _) =>
        {
            await OpenAsync();
            second.Start();
            await GetObsAsync();
        };
    }

    /// <inheritdoc/>
    protected override async void OnFormClosing(FormClosingEventArgs closing)
    {
        base.OnFormClosing(closing);
        if (streamer.Now is null || closing.CloseReason == CloseReason.WindowsShutDown)
        {
            return;
        }

        closing.Cancel = true; // until the stream is stopped
        if (MessageBox.Show(this, "You're live. Stop the stream and close?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
        {
            await streamer.StopAsync();
            while (streamer.Now is not null)
            {
                await Task.Delay(100);
            }

            Close();
        }
    }

    /// <summary>The site in the window, in a browser of its own: another one when that one crashes, so a stream can still be stopped.</summary>
    private async Task OpenAsync()
    {
        Controls.Clear();
        browser.Dispose();
        browser = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
        Controls.Add(browser);
        await browser.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(Program.Home, "browser")));
        var core = browser.CoreWebView2;
        core.Settings.UserAgent += $" HighlrApp/{typeof(MainWindow).Assembly.GetName().Version!.ToString(3)}";
        core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
        core.Settings.IsStatusBarEnabled = false;
        core.ContainsFullScreenElementChanged += (_, _) => Fill(core.ContainsFullScreenElement);
        core.NavigationStarting += (_, going) =>
        {
            if (site.Shows(going.Uri) || going.Uri == connecting)
            {
                return;
            }

            going.Cancel = true;
            if (site.Owns(going.Uri))
            {
                connecting = site.Connect(going.Uri, wayBack.Port); // the site sends that on to the platform's login
                BeginInvoke(() => core.Navigate(connecting));
            }
            else
            {
                away = true;
                Browse(going.Uri);
            }
        };
        core.NewWindowRequested += (_, asked) =>
        {
            asked.Handled = true;
            Browse(asked.Uri);
        };
        core.WebMessageReceived += async (_, message) =>
        {
            if (site.Owns(message.Source))
            {
                await HearAsync(JsonSerializer.Deserialize<Said>(message.WebMessageAsJson, Json)!);
            }
        };
        core.ProcessFailed += async (_, failed) =>
        {
            if (failed.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
            {
                await OpenAsync();
            }
            else if (failed.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
            {
                core.Reload();
            }
        };
        core.Navigate(site.Live);
    }

    private static void Browse(string address)
    {
        if (Uri.TryCreate(address, UriKind.Absolute, out var page) && page.Scheme is "https" or "http")
        {
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
    }

    /// <summary>A clip put full screen has the whole screen, not just this window, which is as it was once that's over.</summary>
    private void Fill(bool screen)
    {
        if (screen)
        {
            (before, WindowState) = (WindowState, FormWindowState.Normal); // maximized already, it would leave the taskbar in sight
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
        }
        else
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            WindowState = before;
        }
    }

    /// <summary>A platform's login came back from the player's browser: the app's account takes it, in this window.</summary>
    private void Take(string word)
    {
        if (connecting.Length > 0) // asked for here
        {
            (connecting, away) = ("", false);
            browser.CoreWebView2.Navigate(site.Finish(word));
            ComeUp();
        }
    }

    /// <summary>The window over all others: Windows lets no program take the focus, but does let one show itself.</summary>
    private void ComeUp()
    {
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        TopMost = true;
        Activate();
        TopMost = false;
    }

    /// <summary>Makes way for the game of a stream that just started: this window to another screen, if there is one, the focus to the game.</summary>
    private async Task MakeWayAsync(Game game)
    {
        if (streamer.Now is null)
        {
            return;
        }

        var window = game.In(Desktop.Windows());
        if (window is null)
        {
            GoFrom(Screen.PrimaryScreen!); // where a game that's still starting opens, as a rule
        }

        while (window is null)
        {
            await Task.Delay(second.Interval);
            if (streamer.Now?.Game != game.Name)
            {
                return;
            }

            window = game.In(Desktop.Windows());
        }

        GoFrom(Screen.FromHandle(window.Handle));
        Desktop.Focus(window);
    }

    /// <summary>Leaves a screen for another one, if there is one and this window was there.</summary>
    private void GoFrom(Screen screen)
    {
        if (WindowState == FormWindowState.Minimized || !Screen.FromControl(this).Equals(screen)
            || Screen.AllScreens.FirstOrDefault(other => !other.Equals(screen)) is not { } other)
        {
            return;
        }

        Desktop.Move(this, screen.WorkingArea, other.WorkingArea);
    }

    /// <summary>Back from the browser, a month paid there: the page shows it.</summary>
    private void Back()
    {
        if (away)
        {
            away = false;
            browser.Reload();
        }
    }

    private async Task GetObsAsync()
    {
        if (obs.Ready)
        {
            return;
        }

        try
        {
            var far = new Progress<double>(done => percent = done);
            await Task.Run(() => obs.GetAsync(Http, far));
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException)
        {
            obsError = $"OBS couldn't be downloaded: {e.Message} Close Highlr and open it again to try once more.";
        }
    }

    private static bool Voices => VoiceChat.On(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    /// <summary>The game a window in front shows someone playing, if the stream goes over to it by itself: not to Minecraft with its voice chat on.</summary>
    private Game? Follows(Window front) =>
        settings.FollowGame && Library.Played(games, front) is { } game && !(game.Name == "Minecraft" && Voices) ? game : null;

    /// <summary>Tells the site which game the stream went over to; again until it heard it, or it's yet another one.</summary>
    private async Task TellAsync(Cast cast)
    {
        while (streamer.Now?.Game == cast.Game.Name)
        {
            try
            {
                await site.PlaysAsync(Http, cast.Key, cast.Game.Name);
                return;
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
            {
                await Task.Delay(TimeSpan.FromSeconds(5));
            }
        }
    }

    /// <summary>One look at the PC and the stream, for the page.</summary>
    private async Task LookAsync()
    {
        if (looking || browser.Source is not { } page || !site.Owns(page.AbsoluteUri))
        {
            return;
        }

        looking = true;
        try
        {
            var state = await Task.Run(() =>
            {
                var windows = Desktop.Windows();
                return new State(
                    new ObsState(obs.Ready, percent, obsError),
                    [.. games.Select(game => new GameState(game.Name, game.In(windows) is not null, Library.Known.Contains(game)))],
                    (from window in windows from game in games where game.Owns(window) select game.Name).FirstOrDefault(""),
                    Hardware.Microphones(), settings.Microphone, settings.Gain, settings.Even, streamer.Muted, settings.Quieter, settings.Quality, settings.FollowGame,
                    !settings.Discord ? "off" : streamer.HearsDiscord || windows.Exists(VoiceChat.IsDiscord) ? "on" : "missing", Voices, streamer.Now, streamer.Error);
            });
            Tell(state);
        }
        finally
        {
            looking = false;
        }
    }

    /// <summary>Tells the page something, if it's one of the site's.</summary>
    private void Tell<T>(T word)
    {
        if (browser.Source is { } page && site.Owns(page.AbsoluteUri))
        {
            browser.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(word, Json));
        }
    }

    /// <summary>Tells the page how loud a microphone would be on a stream, until one starts, or the page asks no more.</summary>
    private async Task ListenAsync(Microphone microphone)
    {
        listens = (microphone.Id, DateTime.UtcNow + Attention);
        if (!listening)
        {
            listening = true;
            await Ear.ListenAsync(
                () => streamer.Now is null && DateTime.UtcNow < listens.Until ? listens.Microphone : null,
                new Progress<double>(loudest => Tell(Level.Of(loudest, settings.Gain))),
                () => settings.Even ? settings.Gain : null);
            listening = false;
        }
    }

    private async Task HearAsync(Said said)
    {
        switch (said.Type)
        {
            case "hello":
                games = await Task.Run(Library.Here.Games);
                await LookAsync();
                break;
            case "live" when obs.Ready && said.For(site, games, Hardware.Microphones()) is { } cast:
                Keep(settings with { Microphone = cast.Microphone.Id, Gain = cast.Gain });
                cast = cast with { Quieter = settings.Quieter, Quality = settings.Quality, Even = settings.Even };
                await Task.WhenAll(streamer.StartAsync(cast, Hardware.GraphicsCards()), MakeWayAsync(cast.Game));
                Desktop.Release(); // OBS is there: it takes the focus while it starts, though it shows no window
                if (streamer.Error.Length > 0)
                {
                    ComeUp(); // the game is in front by now, and the page says what went wrong
                }

                break;
            case "live":
                streamer.Error = "Highlr can't stream that. Close it, open it again, and pick a game once more.";
                break;
            case "game" when games.Find(game => game.Name == said.Game) is { } game:
                streamer.SwitchTo(game);
                break;
            case "follow":
                Keep(settings with { FollowGame = said.Follow });
                break;
            case "discord":
                Keep(settings with { Discord = said.Discord });
                streamer.Discord = said.Discord;
                break;
            case "mic" when Hardware.Microphones().Find(microphone => microphone.Id == said.Mic) is { } microphone:
                Keep(settings with { Microphone = microphone.Id });
                streamer.Change(cast => cast with { Microphone = microphone });
                break;
            case "listen":
                await ListenAsync(Hardware.Microphones().Find(microphone => microphone.Id == said.Mic) ?? Microphone.Default);
                break;
            case "gain":
                Keep(settings with { Gain = said.Louder });
                streamer.Change(cast => cast with { Gain = said.Louder });
                break;
            case "even":
                Keep(settings with { Even = said.Even });
                streamer.Change(cast => cast with { Even = said.Even });
                break;
            case "muted":
                streamer.Change(cast => cast with { Muted = said.Muted });
                break;
            case "quieter":
                Keep(settings with { Quieter = said.Softer });
                streamer.Change(cast => cast with { Quieter = said.Softer });
                break;
            case "quality":
                Keep(settings with { Quality = said.Kbps });
                streamer.Change(cast => cast with { Quality = said.Kbps });
                break;
            case "keep":
                streamer.KeepOn();
                break;
            case "stop":
                await streamer.StopAsync();
                break;
        }
    }

    private void Keep(Settings changed) => (settings = changed).Save(Program.Home);
}
