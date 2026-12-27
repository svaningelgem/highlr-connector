using System.Security.Cryptography;
using Microsoft.Web.WebView2.Core;

namespace Highlr;

/// <summary>Where Highlr.exe starts, and the app.</summary>
public static class Program
{
    /// <summary>The app's folder on this PC.</summary>
    internal static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Highlr");

#pragma warning disable IL3000 // code in that one file has no place of its own: that's how it's seen
    /// <summary>Whether this is Highlr.exe as it's published, one file: not what a developer builds.</summary>
    internal static bool Published => typeof(Program).Assembly.Location.Length == 0;
#pragma warning restore IL3000

    /// <summary>What a stream is made with: OBS, and the script in it. A version goes on with one that's on when that's the same.</summary>
    public static string Kit
    {
        get
        {
            using var script = ObsSettings.Script();
            return $"{ObsBuild.Current.Version} {Convert.ToHexStringLower(SHA256.HashData(script))}";
        }
    }

    /// <summary>Starts the newest release's <see cref="Run"/>: what a developer builds runs its own.</summary>
    [STAThread]
    private static void Main(string[] args)
    {
        var newest = typeof(Program).Assembly;
        if (Published)
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            newest = new Newest(Home, Releases.Current).GetAsync(http).GetAwaiter().GetResult();
        }

        newest.GetType(typeof(Program).FullName!)!.GetMethod(nameof(Run))!.CreateDelegate<Action<string[]>>()(args);
    }

    /// <summary>
    /// Opens the window; `--site https://...` for a Highlr server of your own. Every Highlr.exe there is looks for this method in a newer
    /// release: it can't be called anything else, or take anything else.
    /// </summary>
    public static void Run(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.Dark);
        var installed = new Installed(Home, Shortcut.Places["menu"]);
        if (Published && installed.RunsInsteadOf(Environment.ProcessPath!, args))
        {
            return;
        }

        using var only = new Mutex(true, "Highlr.App", out var first);
        if (!first)
        {
            if (Published && installed.IsOlderThan(Environment.ProcessPath!))
            {
                MessageBox.Show("Highlr is open already. Close it, and open this one again: it's newer.", "Highlr");
            }
            else if (Desktop.Windows().Find(window => window.IsApp) is { } open)
            {
                Desktop.Raise(open);
            }

            return;
        }

        try
        {
            CoreWebView2Environment.GetAvailableBrowserVersionString();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show("Highlr needs Microsoft Edge WebView2, a part of Windows this PC doesn't have yet: https://go.microsoft.com/fwlink/p/?LinkId=2124703", "Highlr");
            return;
        }

        if (Published)
        {
            foreach (var place in Shortcut.Everywhere)
            {
                place.Mend(Environment.ProcessPath!); // the player may have made one to a download, which can be deleted then
            }
        }

        Application.Run(MainWindow.Open(new Site(new Uri(args is ["--site", var address, ..] ? address : "https://highlr.com"))).Window);
    }

    /// <summary>
    /// Goes on in the place of an older version, with all that one had: its window, the stream that's on. Done once that's seen to work. When it isn't, nothing
    /// has changed, and the older one goes on. Every version since 1.3 looks for this method, and <see cref="Kit"/>, in a newer one: they can't be called
    /// anything else, or take anything else.
    /// </summary>
    public static Task TakeOverAsync(IReadOnlyDictionary<string, object> all) => MainWindow.TakeOverAsync(all);
}
