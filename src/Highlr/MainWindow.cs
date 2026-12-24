using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Highlr;

/// <summary>
/// The app's window: the Highlr site, logged in to the player's account, and what its Go live tab needs from this PC.
///
/// The page and the app talk through the browser in the window (WebView2): each second the page hears how things are here
/// (<see cref="State"/>); it says what to stream, when to stop and how loud the microphone goes (<see cref="Said"/>).
/// </summary>
internal sealed class MainWindow : Form
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Highlr");

    private readonly Site site;
    private readonly System.Windows.Forms.Timer second = new() { Interval = 1000 };
    private readonly ObsFolder obs = new(Home, ObsBuild.Current);
    private readonly Streamer streamer;
    private WebView2 browser = new();
    private Settings settings = Settings.Load(Home);
    private List<Game> games = Library.Here.Games();
    private double percent;
    private string obsError = "";
    private bool looking, away;

    /// <summary>A window on that site.</summary>
    public MainWindow(Site site)
    {
        this.site = site;
        streamer = new Streamer(obs, Desktop.Windows);
        Text = "Highlr";
        using var icon = typeof(MainWindow).Assembly.GetManifestResourceStream("highlr.ico")!;
        Icon = new Icon(icon);
        (ClientSize, MinimumSize, BackColor) = (new Size(1100, 860), new Size(720, 600), Color.FromArgb(13, 14, 20));
        StartPosition = FormStartPosition.CenterScreen;
        second.Tick += async (_, _) => await LookAsync();
        Activated += (_, _) => Back();
        Load += async (_, _) =>
        {
            await OpenAsync(site.Live);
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
    private async Task OpenAsync(string page)
    {
        Controls.Clear();
        browser.Dispose();
        browser = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
        Controls.Add(browser);
        await browser.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(Home, "browser")));
        var core = browser.CoreWebView2;
        core.Settings.UserAgent += $" HighlrApp/{Application.ProductVersion.Split('+')[0]}";
        core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
        core.Settings.IsStatusBarEnabled = false;
        core.NavigationStarting += (_, going) =>
        {
            if (!site.Shows(going.Uri))
            {
                going.Cancel = away = true;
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
                await OpenAsync(site.Live);
            }
            else if (failed.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
            {
                core.Reload();
            }
        };
        core.Navigate(page);
    }

    private static void Browse(string address)
    {
        if (Uri.TryCreate(address, UriKind.Absolute, out var page) && page.Scheme is "https" or "http")
        {
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
    }

    /// <summary>Back from the browser, a platform connected or a month paid there: the page shows it.</summary>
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
            using var http = new HttpClient();
            http.DefaultRequestHeaders.UserAgent.ParseAdd("highlr-connector");
            var far = new Progress<double>(done => percent = done);
            await Task.Run(() => obs.GetAsync(http, far));
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException)
        {
            obsError = $"OBS couldn't be downloaded: {e.Message} Close Highlr and open it again to try once more.";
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
                    Hardware.Microphones(), settings.Microphone, settings.Gain,
                    VoiceChat.On(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)), streamer.Now, streamer.Error);
            });
            browser.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(state, Json));
        }
        catch (IOException)
        {
            // a game was writing what was read: the next look will do
        }
        finally
        {
            looking = false;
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
                Keep(new Settings(cast.Microphone.Id, cast.Gain));
                await streamer.StartAsync(cast, Hardware.GraphicsCards());
                break;
            case "live":
                streamer.Error = "Highlr can't stream that. Close it, open it again, and pick a game once more.";
                break;
            case "gain":
                Keep(settings with { Gain = said.Louder });
                await streamer.LouderAsync(said.Louder);
                break;
            case "stop":
                await streamer.StopAsync();
                break;
        }
    }

    private void Keep(Settings changed) => (settings = changed).Save(Home);
}
