using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Highlr.Tests;

public sealed class SiteTests : IDisposable
{
    private const string Key = "0123456789abcdef0123456789abcdef", Server = "rtmps://highlr.example:1936/live";
    private static readonly Site Site = new(new Uri("https://highlr.example"));
    private readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    [Theory]
    [InlineData("https://highlr.example/setup", true)]
    [InlineData("https://highlr.example/oauth/youtube?then=setup", false)]
    [InlineData("https://www.paypal.com/checkoutnow?token=1", false)]
    [InlineData("http://highlr.example/setup", false)]
    [InlineData("https://highlr.example.org/setup", false)]
    [InlineData("https://highlr.example:8443/setup", false)]
    [InlineData("https://highlr.example@elsewhere.org/", false)]
    [InlineData("nothing", false)]
    public void OnlyTheSitesOwnPagesOpenInTheApp(string address, bool here) => Assert.Equal(here, Site.Shows(address));

    [Fact]
    public void ALoginComesBackToThisPc()
    {
        Assert.Equal("https://highlr.example/oauth/youtube?as=4&then=setup&app=50123", Site.Connect("https://highlr.example/oauth/youtube?as=4&then=setup", 50123));
        Assert.Equal("https://highlr.example/oauth/twitch?app=50123", Site.Connect("https://highlr.example/oauth/twitch", 50123));
        Assert.Equal("https://highlr.example/connect/finish?state=a%26b", Site.Finish("a&b"));
    }

    [Fact]
    public void AStreamGoesToTheSiteWithItsKey() => Assert.True(PageSays.Read<Start>(PageSays.Start).IsFor(Site));

    [Theory]
    [InlineData("rtmp://highlr.example:1936/live", Key)]
    [InlineData("rtmps://elsewhere.org:1936/live", Key)]
    [InlineData("rtmps://elsewhere.org:443@highlr.example/live", Key)] // OBS reads the first name there as the server, .NET the last
    [InlineData("rtmps://highlr.example\\@elsewhere.org/live", Key)]
    [InlineData("", Key)]
    [InlineData(Server, "key with\nmore")]
    [InlineData(Server, "")]
    public void NothingElseIsStreamed(string server, string key) => Assert.False((PageSays.Read<Start>(PageSays.Start) with { Server = server, Key = key }).IsFor(Site));

    [Fact]
    public async Task TheSiteHearsWhichGameTheStreamIsOf()
    {
        var hears = new Hears();
        await Site.PlaysAsync(new HttpClient(hears), Key, "One & Two");
        Assert.Equal(("POST https://highlr.example/start", Key, "game=One+%26+Two"), hears.Heard);
        hears.Answer = HttpStatusCode.BadGateway;
        await Assert.ThrowsAsync<HttpRequestException>(() => Site.PlaysAsync(new HttpClient(hears), Key, "Two"));
    }

    [Fact]
    public void WhatThePageKeepsIsThereTheNextTime()
    {
        Assert.Empty(Kept.Load(scratch.At("home")));
        Kept.Save(scratch.At("home"), PageSays.Read<Keep>("""{"type": "keep", "settings": {"mic": "{a}", "gain": -3.5, "more": {"even": true}}}""").Settings);
        Assert.Equal("""{"mic":"{a}","gain":-3.5,"more":{"even":true}}""", Kept.Load(scratch.At("home")).ToJsonString());
        Assert.Throws<ArgumentException>(() => Kept.Save(scratch.At("home"), new() { ["a"] = new string('x', 1 << 17) }));
        scratch.Write("home/settings.json", "{ half a fi");
        Assert.Empty(Kept.Load(scratch.At("home")));
        scratch.Write("home/settings.json", "[1]");
        Assert.Empty(Kept.Load(scratch.At("home")));
    }

    [Fact]
    public void ThePageHearsWhatThisAppCanDo()
    {
        var pc = new Pc("10.0", [], [new(2560, 1440, true)], [new("Headset", "{a}")]);
        var state = new State("1.0.0", ["start"], new(true, 100, ""), pc, [new("Fortnite", true, true)], "Fortnite", [new("Discord", false)], false,
            new Dictionary<string, bool> { ["menu"] = true, ["desktop"] = false }, ["mute"], new() { ["gain"] = 3 }, null, PageSays.Setup with { Sources = [] }, "");
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""
                {"type": "state", "version": "1.0.0", "can": ["start"], "obs": {"ready": true, "percent": 100, "error": ""},
                 "pc": {"windows": "10.0", "cards": [], "screens": [{"width": 2560, "height": 1440, "main": true}], "microphones": [{"name": "Headset", "id": "{a}"}]},
                 "games": [{"name": "Fortnite", "running": true, "known": true}], "front": "Fortnite", "programs": [{"name": "Discord", "there": false}],
                 "voices": false, "shortcuts": {"menu": true, "desktop": false}, "keys": ["mute"], "kept": {"gain": 3}, "live": null,
                 "setup": {"game": "Fortnite", "sources": [], "picture": {"width": 1920, "height": 1080, "fps": 60, "kbps": 8000, "encoders": {}}, "follow": 0, "closing": 120},
                 "error": ""}
                """),
            JsonSerializer.SerializeToNode(state, MainWindow.Json)));
    }

    private sealed class Hears : HttpMessageHandler
    {
        public (string Asked, string Key, string Said) Heard { get; private set; }

        public HttpStatusCode Answer { get; set; } = HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Heard = ($"{request.Method} {request.RequestUri}", request.Headers.GetValues("X-Highlr-Key").Single(), await request.Content!.ReadAsStringAsync(cancel));
            return new HttpResponseMessage(Answer);
        }
    }
}
