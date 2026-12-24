using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Web;

namespace Highlr;

/// <summary>
/// Where the player's browser goes after a platform's login: an address on this PC, which only the app listens on. The site sends
/// it there with the word to take the login with. So that's for the app's account, whoever the browser is logged in as, and
/// the browser never shows the site.
/// </summary>
public sealed class WayBack : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);

    /// <summary>Listens, on a port that's free.</summary>
    public WayBack()
    {
        listener.Start();
        _ = ListenAsync();
    }

    /// <summary>A browser came back with a login: the word to take it with. Not on the window's thread.</summary>
    public event Action<string>? Connected;

    /// <summary>The port, for the site to send the browser to.</summary>
    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <inheritdoc/>
    public void Dispose() => listener.Dispose();

    private async Task ListenAsync()
    {
        try
        {
            while (true)
            {
                _ = AnswerAsync(await listener.AcceptTcpClientAsync()); // side by side: a browser opens lines it doesn't use
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
            // the app closes
        }
    }

    private async Task AnswerAsync(TcpClient browser)
    {
        using var line = browser;
        using var soon = new CancellationTokenSource(Patience);
        try
        {
            using var hears = new StreamReader(browser.GetStream(), Encoding.ASCII);
            var asked = await hears.ReadLineAsync(soon.Token) ?? "";
            while (!string.IsNullOrEmpty(await hears.ReadLineAsync(soon.Token)))
            {
                // the rest of what a browser says, all of it before the answer: else it may not show that
            }

            var came = HttpUtility.ParseQueryString(asked.Split(' ') is ["GET", ['/', '?', .. var query], _] ? query : "");
            var said = (came["connected"], came["refused"]) switch
            {
                ({ } _, _) => "Done. Highlr goes on in its own window: you can close this tab.",
                (_, { } why) => $"Nothing was connected. {why}",
                _ => "",
            };
            var answer = $"HTTP/1.1 {(said.Length > 0 ? "200 OK" : "404 Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\nConnection: close\r\n\r\n{Page(said)}";
            await browser.GetStream().WriteAsync(Encoding.UTF8.GetBytes(answer), soon.Token);
            if (came["connected"] is { } word)
            {
                Connected?.Invoke(word);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException)
        {
            // a line that wasn't used, or the browser went away
        }
    }

    private static string Page(string said) => $$"""
        <!DOCTYPE html><html lang="en"><meta charset="utf-8"><title>Highlr</title>
        <style>body{background:#0d0e14;color:#eceef6;font:20px system-ui,sans-serif;display:grid;place-content:center;height:90vh;text-align:center}</style>
        <h1>Highlr</h1><p>{{HttpUtility.HtmlEncode(said)}}</p></html>
        """;
}
