using System.Net;
using System.Net.Sockets;
using Xunit;

namespace Highlr.Tests;

public sealed class WayBackTests : IDisposable
{
    private readonly WayBack wayBack = new();
    private readonly HttpClient browser = new();
    private readonly List<string> words = [];

    public WayBackTests() => wayBack.Connected += words.Add;

    public void Dispose()
    {
        browser.Dispose();
        wayBack.Dispose();
    }

    private async Task<(HttpStatusCode Status, string Page)> OpenAsync(string path)
    {
        using var answer = await browser.GetAsync($"http://127.0.0.1:{wayBack.Port}{path}", TestContext.Current.CancellationToken);
        return (answer.StatusCode, await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ABrowserThatComesBackBringsTheWordAndIsDone()
    {
        using var unused = new TcpClient(); // a line a browser opens ahead, and leaves
        await unused.ConnectAsync(IPAddress.Loopback, wayBack.Port, TestContext.Current.CancellationToken);
        var (status, page) = await OpenAsync("/?connected=a-b_c%26d");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("you can close this tab", page);
        Assert.Equal(["a-b_c&d"], words);
    }

    [Fact]
    public async Task WithoutALoginItSaysWhy()
    {
        var (status, page) = await OpenAsync("/?refused=YouTube%3A+%3Cb%3Eaccess_denied");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Nothing was connected. YouTube: &lt;b&gt;access_denied", page);
        Assert.Equal(HttpStatusCode.NotFound, (await OpenAsync("/favicon.ico")).Status);
        Assert.Empty(words);
    }
}
