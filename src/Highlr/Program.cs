using Microsoft.Web.WebView2.Core;

namespace Highlr;

/// <summary>Where Highlr.exe starts, and the app.</summary>
public static class Program
{
    /// <summary>The app's folder on this PC.</summary>
    internal static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Highlr");

    /// <summary>Starts the newest release's <see cref="Run"/>, once this is published as one file: what a developer builds runs its own.</summary>
    [STAThread]
    private static void Main(string[] args)
    {
        var newest = typeof(Program).Assembly;
#pragma warning disable IL3000 // code in that one file has no place of its own: that's how it's seen
        if (newest.Location.Length == 0)
#pragma warning restore IL3000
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
        using var only = new Mutex(true, "Highlr.App", out var first);
        if (!first)
        {
            MessageBox.Show("Highlr is open already.", "Highlr");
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

        Application.Run(new MainWindow(new Site(new Uri(args is ["--site", var address] ? address : "https://highlr.com"))));
    }
}
