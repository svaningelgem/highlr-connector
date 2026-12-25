using System.Net;
using System.Text.Json;
using Xunit;

namespace Highlr.Tests;

public sealed class SiteTests : IDisposable
{
    private const string Key = "0123456789abcdef0123456789abcdef", Server = "rtmps://highlr.example:1936/live";
    private static readonly Site Site = new(new Uri("https://highlr.example"));
    private static readonly Microphone Headset = new("Headset", "{0.0.1.00000000}.{a}");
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
    public void AStreamIsWhatThePagePicked()
    {
        var said = new Said("live", Server, Key, "Minecraft", Headset.Id, 11.1);
        var minecraft = Library.Known.Single(game => game.Name == "Minecraft");
        Assert.Equal(new Cast(Server, Key, minecraft, Headset, 11.1), said.For(Site, Library.Known, [Microphone.Default, Headset]));
        Assert.Equal(Microphone.Default, said.For(Site, Library.Known, [Microphone.Default])!.Microphone);
        Assert.Equal(20, (said with { Gain = 400 }).For(Site, Library.Known, [])!.Gain);
    }

    [Theory]
    [InlineData("rtmp://highlr.example:1936/live", Key, "Minecraft")]
    [InlineData("rtmps://elsewhere.org:1936/live", Key, "Minecraft")]
    [InlineData("", Key, "Minecraft")]
    [InlineData(Server, "key with\nmore", "Minecraft")]
    [InlineData(Server, "", "Minecraft")]
    [InlineData(Server, Key, "Not here")]
    public void NothingElseIsStreamed(string server, string key, string game) => Assert.Null(new Said("live", server, key, game).For(Site, Library.Known, []));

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
    public void AStreamFollowsToAnotherGameOnlyWhenToldTo()
    {
        scratch.Write("home/settings.json", """{"Microphone": "{mic}", "Gain": 6}""");
        Assert.Equal(new Settings("{mic}", 6, FollowGame: false), Settings.Load(scratch.At("home")));
        new Settings(FollowGame: true).Save(scratch.At("home"));
        Assert.True(Settings.Load(scratch.At("home")).FollowGame);
    }

    [Fact]
    public void DiscordIsOnlyHeardWhenToldTo()
    {
        scratch.Write("home/settings.json", """{"Microphone": "{mic}", "Gain": 6, "FollowGame": true}""");
        Assert.False(Settings.Load(scratch.At("home")).Discord);
        new Settings(Discord: true).Save(scratch.At("home"));
        Assert.True(Settings.Load(scratch.At("home")).Discord);
        Assert.False(new Streamer(new ObsFolder(scratch.Folder, ObsBuild.Current), _ => []).Discord);
    }

    [Fact]
    public void ThePageSetsTheSoundAndThePictureWithinReason()
    {
        var said = JsonSerializer.Deserialize<Said>("""{"type": "quality", "quality": 8000, "quieter": 12.5, "muted": true}""", JsonSerializerOptions.Web)!;
        Assert.Equal((8000, 12.5, true), (said.Kbps, said.Softer, said.Muted));
        Assert.Equal((2500, 0), ((said with { Quality = 0 }).Kbps, (said with { Quieter = -9 }).Softer));
        Assert.Equal((20000, 30), ((said with { Quality = 900000 }).Kbps, (said with { Quieter = 99 }).Softer));
    }

    [Fact]
    public void ThePictureIsAtItsBestAndTheGameAsLoudAsItIsUntilToldOtherwise()
    {
        scratch.Write("home/settings.json", """{"Microphone": "{mic}", "Gain": 6, "FollowGame": true, "Discord": true}""");
        var settings = Settings.Load(scratch.At("home"));
        Assert.Equal((12000, 0), (settings.Quality, settings.Quieter));
        (settings with { Quality = 8000, Quieter = 5 }).Save(scratch.At("home"));
        Assert.Equal(settings with { Quality = 8000, Quieter = 5 }, Settings.Load(scratch.At("home")));
        Assert.False(new Streamer(new ObsFolder(scratch.Folder, ObsBuild.Current), _ => []).Muted);
    }

    [Fact]
    public void WhatWasUsedLastIsRemembered()
    {
        Assert.Equal(new Settings(), Settings.Load(scratch.At("home")));
        new Settings(Headset.Id, 6).Save(scratch.At("home"));
        Assert.Equal(new Settings(Headset.Id, 6), Settings.Load(scratch.At("home")));
        scratch.Write("home/settings.json", "{ half a fi");
        Assert.Equal(new Settings(), Settings.Load(scratch.At("home")));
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
