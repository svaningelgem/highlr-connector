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
    public void WhatWasUsedLastIsRemembered()
    {
        Assert.Equal(new Settings(), Settings.Load(scratch.At("home")));
        new Settings(Headset.Id, 6).Save(scratch.At("home"));
        Assert.Equal(new Settings(Headset.Id, 6), Settings.Load(scratch.At("home")));
        scratch.Write("home/settings.json", "{ half a fi");
        Assert.Equal(new Settings(), Settings.Load(scratch.At("home")));
    }
}
