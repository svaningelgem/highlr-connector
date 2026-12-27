using System.Diagnostics;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Highlr;

/// <summary>
/// The app in its window: the Highlr site, logged in to the player's account, and what its pages can have done on this PC.
///
/// The site knows how a stream is best made, the app only what's here, and how it's done: a page asks for that by name (<see cref="can"/>), through the
/// browser in the window (WebView2). It hears how things are each second (<see cref="State"/>), and how loud everything is more often
/// (<see cref="Level"/>). The site itself hears when the stream goes over to another game: any page may be open then. Only a platform's login and a
/// payment open in the player's browser; from a login it comes back here (<see cref="WayBack"/>).
///
/// The window and the browser in it are Windows' and WebView2's own, nothing is made of them here: so a newer version of the app can go on with both, and with
/// the stream that's on, while they're in use (<see cref="UpdateAsync"/>).
/// </summary>
internal sealed partial class MainWindow
{
    /// <summary>What the window is called, or begins with while a stream is on.</summary>
    internal const string Name = "Highlr";

    /// <summary>Where what went wrong in the app is kept.</summary>
    internal static readonly string Errors = Path.Combine(Program.Home, "errors.txt");

    /// <summary>How the page and the app write what they say to each other.</summary>
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
    };

    private static readonly HttpClient Http = new() { DefaultRequestHeaders = { { "User-Agent", "highlr-connector" } } };
    private static readonly TimeSpan Attention = TimeSpan.FromSeconds(10);

    private readonly Site site;
    private readonly System.Windows.Forms.Timer second = new() { Interval = 1000 };
    private readonly ObsFolder obs = new(Program.Home, ObsBuild.Current);
    private readonly Streamer streamer;
    private readonly WayBack wayBack = new();
    private readonly Keys keys = new();
    private readonly Dictionary<string, Func<JsonElement, Task>> can;
    private readonly string version = typeof(MainWindow).Assembly.GetName().Version!.ToString(3);
    private readonly List<string> cards = Hardware.GraphicsCards();
    private WebView2 browser = new();
    private JsonObject kept = Kept.Load(Program.Home);
    private List<Game> games = Library.Here.Games();
    private double percent;
    private string obsError = "", connecting = "";
    private bool looking, listening, away, gone;
    private (Source Source, DateTime Until) listens; // to that one, so long, unless the page asks again
    private FormWindowState before;

    private MainWindow(Site site, Form window)
    {
        (this.site, Window) = (site, window);
        can = new()
        {
            ["hello"] = _ => HelloAsync(),
            ["keep"] = asked => Done(() => Remember(Read<Keep>(asked).Settings)),
            ["shortcut"] = asked => Done(() => Put(Read<PutShortcut>(asked))),
            ["keys"] = asked => Done(() => keys.Listen(Read<HearKeys>(asked).Keys)),
            ["play"] = asked => Done(() => Sound(new MemoryStream(Convert.FromBase64String(Read<Play>(asked).Sound)))),
            ["listen"] = asked => ListenAsync(Read<Listen>(asked).Source),
            ["start"] = asked => StartAsync(Read<Start>(asked)),
            ["change"] = asked => Done(() => ChangeTo(Read<Change>(asked).Setup)),
            ["stay"] = _ => Done(streamer!.KeepOn),
            ["stop"] = _ => streamer!.StopAsync(),
            ["update"] = _ => UpdateAsync(),
        };
        streamer = new Streamer(obs, site, Desktop.Windows) { Follows = Follows };
        streamer.Switched += async cast => await TellAsync(cast);
        streamer.Heard += loudest => Tell(Level.Of(loudest));
        streamer.Went += on =>
        {
            Sounded(on ? "live.wav" : "over.wav"); // the app's own: whatever a page says, or doesn't, the player hears it
            Named();
        };
        streamer.GameClosed += () =>
        {
            WithBrowser(core =>
            {
                if (core.Source != site.Live)
                {
                    core.Navigate(site.Live); // the page that says so
                }
            });
            ComeUp();
        };
        keys.Heard += name => Tell(new KeyPressed(name));
        wayBack.Connected += word => Window.BeginInvoke(() => Take(word));
        second.Tick += async (_, _) => await LookAsync();
    }

    /// <summary>The window itself.</summary>
    public Form Window { get; }

    /// <summary>The app, opened on that site.</summary>
    public static MainWindow Open(Site site)
    {
        var app = new MainWindow(site, new Form { ClientSize = new Size(1100, 860), StartPosition = FormStartPosition.CenterScreen });
        ObsSettings.Forget(app.obs.Path); // one the app couldn't clean up, when it crashed
        app.Attach();
        app.Window.Load += async (_, _) =>
        {
            await app.OpenAsync();
            await app.GetObsAsync();
        };
        return app;
    }

    /// <summary>The app, going on in the place of another version of it (<see cref="Program.TakeOverAsync"/>).</summary>
    public static async Task TakeOverAsync(IReadOnlyDictionary<string, object> all)
    {
        var app = new MainWindow(new Site((Uri)all["site"]), (Form)all["window"]) { browser = (WebView2)all["browser"] };
        app.Attach();
        try
        {
            await app.streamer.GoOnAsync(all);
            await app.LookAsync();
            app.streamer.Watch(); // the last: from here on OBS is heard by this one
        }
        catch
        {
            app.Detach();
            app.wayBack.Dispose();
            throw;
        }

        _ = app.GetObsAsync(); // it may have another one than that version
    }

    /// <summary>
    /// Has another version of the app go on in this one's place. This one stays in memory, and goes on itself when that doesn't work. InvalidOperationException
    /// with the reason then, or when it has to wait.
    /// </summary>
    internal async Task HandOverAsync(Assembly another)
    {
        if (gone)
        {
            return;
        }

        var program = another.GetType(typeof(Program).FullName!)!;
        var later = streamer.Starting ? "your stream is starting"
            : !obs.Ready && obsError.Length == 0 ? "OBS is still being downloaded"
            : streamer.Now is not null && !Program.Kit.Equals(program.GetProperty(nameof(Program.Kit))!.GetValue(null)) ? "it comes with another OBS, so once your stream is over"
            : "";
        if (later.Length > 0)
        {
            throw new InvalidOperationException($"Not now: {later}.");
        }

        gone = true;
        var all = new Dictionary<string, object> { ["window"] = Window, ["browser"] = browser, ["site"] = site.Address };
        await streamer.LetGoAsync(all);
        Detach();
        try
        {
            await program.GetMethod(nameof(Program.TakeOverAsync))!.CreateDelegate<Func<IReadOnlyDictionary<string, object>, Task>>()(all);
        }
        catch (Exception e)
        {
            Attach();
            try
            {
                await streamer.GoOnAsync(all);
                streamer.Watch();
            }
            catch
            {
                ((Process)all["obs"]).Kill(true); // it says nothing to this one either: nobody could stop it
                streamer.Error = "OBS closed by itself.";
            }

            throw new InvalidOperationException($"Version {another.GetName().Version!.ToString(3)} doesn't work here: {e.Message}", e);
        }

        if (connecting.Length == 0)
        {
            wayBack.Dispose(); // else a login is still to come back: that opens in the window, whichever version has it
        }
    }

    /// <summary>The newest release goes on in this one's place, if that's another one.</summary>
    private async Task UpdateAsync()
    {
        var newest = Program.Published ? await new Newest(Program.Home, Releases.Current).GetAsync(Http) : typeof(Program).Assembly;
        if (newest != typeof(Program).Assembly)
        {
            await HandOverAsync(newest);
        }
    }

    /// <summary>The window is this version's: how it looks, and what happens in it.</summary>
    private void Attach()
    {
        gone = false;
        Application.ThreadException += Note; // in the place of an older version's: there's one
        using var icon = typeof(MainWindow).Assembly.GetManifestResourceStream("highlr.ico")!;
        (Window.Icon, Window.MinimumSize, Window.BackColor) = (new Icon(icon), new Size(720, 600), Color.FromArgb(13, 14, 20));
        Named();
        Application.AddMessageFilter(keys);
        Window.Activated += Back;
        Window.FormClosing += AskFirst;
        if (browser.CoreWebView2 is { } core)
        {
            Attach(core);
        }

        second.Start();
    }

    /// <summary>It's no longer: another version has it.</summary>
    private void Detach()
    {
        second.Stop();
        (gone, listens) = (true, default); // it doesn't listen to the microphone any more either
        keys.Listen(new Dictionary<string, Key>());
        Application.RemoveMessageFilter(keys);
        Window.Activated -= Back;
        Window.FormClosing -= AskFirst;
        var core = browser.CoreWebView2;
        core.ContainsFullScreenElementChanged -= Fill;
        core.NavigationStarting -= Go;
        core.NewWindowRequested -= OpenOutside;
        core.WebMessageReceived -= Hear;
        core.ProcessFailed -= Mend;
        core.PermissionRequested -= Refuse;
        core.ScreenCaptureStarting -= Refuse;
    }

    /// <summary>What nobody saw coming: no box over the game, the app goes on.</summary>
    private static void Note(object? sender, ThreadExceptionEventArgs thrown)
    {
        Directory.CreateDirectory(Program.Home);
        File.AppendAllText(Errors, $"{DateTime.Now:s} {thrown.Exception}{Environment.NewLine}{Environment.NewLine}");
    }

    /// <summary>The window says it when a stream is on.</summary>
    private void Named() => Window.Text = streamer.Now is { } live ? $"{Name} is live: {live.Game}" : Name;

    private void Attach(CoreWebView2 core)
    {
        core.Settings.UserAgent = $"{AppInAgent().Replace(core.Settings.UserAgent, "")} HighlrApp/{version}";
        core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
        core.Settings.IsStatusBarEnabled = false;
        core.ContainsFullScreenElementChanged += Fill;
        core.NavigationStarting += Go;
        core.NewWindowRequested += OpenOutside;
        core.WebMessageReceived += Hear;
        core.ProcessFailed += Mend;
        core.PermissionRequested += Refuse;
        core.ScreenCaptureStarting += Refuse;
    }

    /// <summary>No page gets the camera, the microphone or the screen, whatever the player would say to that: only a stream has them.</summary>
    private static void Refuse(object? sender, CoreWebView2PermissionRequestedEventArgs asked)
    {
        if (asked.PermissionKind is CoreWebView2PermissionKind.Camera or CoreWebView2PermissionKind.Microphone)
        {
            asked.State = CoreWebView2PermissionState.Deny;
        }
    }

    private static void Refuse(object? sender, CoreWebView2ScreenCaptureStartingEventArgs asked) => asked.Cancel = true;

    [GeneratedRegex(@" HighlrApp/\S+")]
    private static partial Regex AppInAgent();

    /// <summary>The window is closed: a stream that's on doesn't stop by mistake.</summary>
    private async void AskFirst(object? sender, FormClosingEventArgs closing)
    {
        if (streamer.Now is null || closing.CloseReason == CloseReason.WindowsShutDown)
        {
            return;
        }

        closing.Cancel = true; // until the stream is stopped
        var sure = MessageBox.Show( // Enter is No
            Window, "You're live. Stop the stream and close?", Window.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (sure == DialogResult.Yes)
        {
            await streamer.StopAsync();
            while (streamer.Now is not null)
            {
                await Task.Delay(100);
            }

            Window.Close();
        }
    }

    /// <summary>The site in the window, in a browser of its own: another one when that one crashes, so a stream can still be stopped.</summary>
    private async Task OpenAsync()
    {
        Window.Controls.Clear();
        browser.Dispose();
        browser = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Window.BackColor };
        Window.Controls.Add(browser);
        await browser.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(Program.Home, "browser")));
        var core = browser.CoreWebView2;
        Attach(core);
        core.Navigate(site.Live);
    }

    /// <summary>A page of the site opens here; a platform's login, and all the rest, in the player's own browser.</summary>
    private void Go(object? sender, CoreWebView2NavigationStartingEventArgs going)
    {
        if (site.Shows(going.Uri) || going.Uri == connecting)
        {
            return;
        }

        going.Cancel = true;
        if (site.Owns(going.Uri))
        {
            connecting = site.Connect(going.Uri, wayBack.Port); // the site sends that on to the platform's login
            Window.BeginInvoke(() => browser.CoreWebView2.Navigate(connecting));
        }
        else
        {
            away = true;
            Browse(going.Uri);
        }
    }

    private void OpenOutside(object? sender, CoreWebView2NewWindowRequestedEventArgs asked)
    {
        asked.Handled = true;
        Browse(asked.Uri);
    }

    private async void Hear(object? sender, CoreWebView2WebMessageReceivedEventArgs message)
    {
        if (site.Owns(message.Source))
        {
            await HearAsync(message.WebMessageAsJson);
        }
    }

    private async void Mend(object? sender, CoreWebView2ProcessFailedEventArgs failed)
    {
        if (failed.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
        {
            await OpenAsync();
        }
        else if (failed.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
        {
            browser.CoreWebView2.Reload();
        }
    }

    private static void Browse(string address)
    {
        if (Uri.TryCreate(address, UriKind.Absolute, out var page) && page.Scheme is "https" or "http")
        {
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
    }

    /// <summary>A clip put full screen has the whole screen, not just this window, which is as it was once that's over.</summary>
    private void Fill(object? sender, object _)
    {
        if (browser.CoreWebView2.ContainsFullScreenElement)
        {
            (before, Window.WindowState) = (Window.WindowState, FormWindowState.Normal); // maximized already, it would leave the taskbar in sight
            Window.FormBorderStyle = FormBorderStyle.None;
            Window.WindowState = FormWindowState.Maximized;
        }
        else
        {
            Window.FormBorderStyle = FormBorderStyle.Sizable;
            Window.WindowState = before;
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
        if (Window.WindowState == FormWindowState.Minimized)
        {
            Window.WindowState = FormWindowState.Normal;
        }

        Window.TopMost = true;
        Window.Activate();
        Window.TopMost = false;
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
        if (Window.WindowState == FormWindowState.Minimized || !Screen.FromControl(Window).Equals(screen)
            || Screen.AllScreens.FirstOrDefault(other => !other.Equals(screen)) is not { } other)
        {
            return;
        }

        Desktop.Move(Window, screen.WorkingArea, other.WorkingArea);
    }

    /// <summary>Back from the browser, a month paid there: the page shows it.</summary>
    private void Back(object? sender, EventArgs _)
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

    /// <summary>The game a window in front shows someone playing, if the stream may go over to it by itself: not to Minecraft with its voice chat on.</summary>
    private Game? Follows(Window front) => Library.Played(games, front) is { } game && !(game.Name == "Minecraft" && Voices) ? game : null;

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
            var screens = Screen.AllScreens.Select(screen => new ScreenState(screen.Bounds.Width, screen.Bounds.Height, screen.Primary)).ToList();
            var state = await Task.Run(() =>
            {
                var windows = Desktop.Windows();
                return new State(
                    version,
                    can.Keys,
                    new ObsState(obs.Ready, percent, obsError),
                    new Pc(Environment.OSVersion.Version.ToString(), cards, screens, Hardware.Microphones()),
                    [.. games.Select(game => new GameState(game.Name, game.In(windows) is not null, Library.Known.Contains(game)))],
                    (from window in windows from game in games where game.Owns(window) select game.Name).FirstOrDefault(""),
                    [.. Scene.Programs.Select(program => new ProgramState(program.Key, windows.Any(program.Value) || streamer.Hears(program.Key)))],
                    Voices,
                    Shortcut.Places.ToDictionary(place => place.Key, place => place.Value.IsThere),
                    keys.Names,
                    kept,
                    streamer.Now,
                    streamer.Setup,
                    streamer.Error);
            });
            if (!gone)
            {
                Named();
                Tell(state);
            }
        }
        finally
        {
            looking = false;
        }
    }

    /// <summary>Tells the page something, if it's one of the site's.</summary>
    private void Tell<T>(T word) => WithBrowser(core =>
    {
        if (site.Owns(core.Source))
        {
            core.PostWebMessageAsJson(JsonSerializer.Serialize(word, Json));
        }
    });

    /// <summary>
    /// Does something in the browser, if it's there. It may just have crashed (<see cref="Mend"/> makes another one then), and that's no reason for whoever
    /// watches the stream to stop.
    /// </summary>
    private void WithBrowser(Action<CoreWebView2> act)
    {
        try
        {
            if (browser.CoreWebView2 is { } core)
            {
                act(core);
            }
        }
        catch (Exception e) when (e is InvalidOperationException or COMException)
        {
            // it's gone
        }
    }

    /// <summary>Does what a page asks; with a number to it, the page hears whether that worked.</summary>
    private async Task HearAsync(string message)
    {
        var (asked, error) = (new Asked(""), "");
        try
        {
            var said = JsonDocument.Parse(message).RootElement;
            asked = Read<Asked>(said);
            await (can.TryGetValue(asked.Type, out var how) ? how(said) : throw new ArgumentException($"this app can't \"{asked.Type}\""));
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException or FormatException or IOException
            or UnauthorizedAccessException or COMException or TimeoutException)
        {
            error = e.Message;
        }

        if (asked.Id is { } id)
        {
            Tell(new Answer(id, error));
        }
    }

    /// <summary>What a page said, as that. JsonException when something's missing.</summary>
    internal static T Read<T>(JsonElement said) => said.Deserialize<T>(Json) ?? throw new JsonException("nothing was said");

    private static Task Done(Action act)
    {
        act();
        return Task.CompletedTask;
    }

    /// <summary>A page is there: the games are looked up again, and it hears how things are.</summary>
    private async Task HelloAsync()
    {
        games = await Task.Run(Library.Here.Games);
        await LookAsync();
    }

    private void Remember(JsonObject settings)
    {
        Kept.Save(Program.Home, settings);
        kept = settings;
    }

    private static void Sounded(string its) => Sound(typeof(MainWindow).Assembly.GetManifestResourceStream(its)!);

    private static void Sound(Stream file)
    {
        var player = new SoundPlayer(file);
        _ = Task.Run(player.PlaySync); // not Play: that lets go of the sound while Windows still plays it
    }

    private static void Put(PutShortcut asked)
    {
        if (!Shortcut.Places.TryGetValue(asked.Place, out var shortcut))
        {
            throw new ArgumentException($"there's no place for a shortcut called \"{asked.Place}\"");
        }

        if (asked.There)
        {
            shortcut.LeadTo(Environment.ProcessPath!);
        }
        else
        {
            shortcut.Remove();
        }
    }

    /// <summary>The game of a setup, one of this PC's.</summary>
    private Game GameOf(Setup setup) => games.Find(game => game.Name == setup.Game) ?? throw new ArgumentException($"there's no {setup.Game} on this PC");

    private async Task StartAsync(Start asked)
    {
        try
        {
            if (!obs.Ready || !asked.IsFor(site))
            {
                throw new ArgumentException("Highlr can't stream that. Close it, open it again, and pick a game once more.");
            }

            var cast = new Cast(asked.Server, asked.Key, GameOf(asked.Setup), Scene.Checked(asked.Setup, site, Hardware.Microphones()));
            await Task.WhenAll(streamer.StartAsync(cast, cards), asked.Away ? MakeWayAsync(cast.Game) : Task.CompletedTask);
            Desktop.Release(); // OBS is there: it takes the focus while it starts, though it shows no window
        }
        catch (ArgumentException e)
        {
            streamer.Error = e.Message; // a page elsewhere sees that too
            throw;
        }

        if (streamer.Error.Length > 0)
        {
            ComeUp(); // the game is in front by now, and the page says what went wrong
        }
    }

    private void ChangeTo(Setup setup) => streamer.Change(GameOf(setup), Scene.Checked(setup, site, Hardware.Microphones()));

    /// <summary>Tells the page how loud a microphone would be on a stream, until one starts, or the page asks no more.</summary>
    private async Task ListenAsync(Source source)
    {
        listens = (Scene.Checked(source, site, Hardware.Microphones()), DateTime.UtcNow + Attention);
        if (!listening)
        {
            listening = true;
            await Ear.ListenAsync(
                () => streamer.Now is null && DateTime.UtcNow < listens.Until ? listens.Source : null,
                new Progress<double>(loudest =>
                {
                    if (listens.Source is { } heard) // else another version of the app has taken over meanwhile
                    {
                        Tell(Level.Of(new Dictionary<string, double> { [heard.Name] = loudest }));
                    }
                }));
            listening = false;
        }
    }
}
