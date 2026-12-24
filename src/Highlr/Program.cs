using Microsoft.Web.WebView2.Core;

namespace Highlr;

internal static class Program
{
    /// <summary>Opens the window; `--site https://...` for a Highlr server of your own.</summary>
    [STAThread]
    private static void Main(string[] args)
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
