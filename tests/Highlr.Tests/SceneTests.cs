using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Highlr.Tests;

/// <summary>What of the page's wishes gets to OBS, and as what.</summary>
public sealed class SceneTests
{
    private static readonly Game Fortnite = Library.Known[0], Minecraft = Library.Known[1];
    private readonly Scene scene = new(PageSays.Site);

    /// <summary>A program's window.</summary>
    private static Window Of(string exe, string type = "Any", string title = "A window") => new(1, 2, $@"C:\{exe}", type, title, 1000);

    /// <summary>The scene's sources, by their name, with those windows on the desktop.</summary>
    private Dictionary<string, JsonNode> Sources(Setup setup, Game game, params Window[] windows) =>
        JsonNode.Parse(scene.Of(setup, game, windows))!["sources"]!.AsArray().ToDictionary(source => (string)source!["name"]!, source => source!);

    private static Setup Checked(Setup setup) => Scene.Checked(setup, PageSays.Site, [Microphone.Default, PageSays.Headset]);

    private static void Refused(string source) => Assert.Throws<ArgumentException>(() => Checked(PageSays.With(source)));

    [Fact]
    public void AStreamIsMadeAsThePageSays()
    {
        var sources = Sources(Checked(PageSays.Setup), Fortnite, Of("FortniteClient-Win64-Shipping.exe", "UnrealWindow", "Fortnite  "), Of("Discord.exe", "Chrome_WidgetWin_1", "#general | Friends"));
        Assert.Equal(["Game", "Game sound", "Mic", "Discord"], sources.Keys);
        Assert.Equal(["game_capture", "wasapi_process_output_capture", "wasapi_input_capture", "wasapi_process_output_capture"], sources.Values.Select(source => (string)source["kind"]!));
        Assert.Equal("Fortnite  :UnrealWindow:FortniteClient-Win64-Shipping.exe", (string)sources["Game"]["settings"]!["window"]!);
        Assert.Equal((string)sources["Game"]["settings"]!["window"]!, (string)sources["Game sound"]["settings"]!["window"]!);
        Assert.False((bool)sources["Game"]["settings"]!["capture_cursor"]!); // Fortnite draws its own
        Assert.Equal(PageSays.Headset.Id, (string)sources["Mic"]["settings"]!["device_id"]!);
        Assert.Equal("#22general | Friends:Chrome_WidgetWin_1:Discord.exe", (string)sources["Discord"]["settings"]!["window"]!);
        Assert.Equal(
            ["Gain gain_filter", "Room expander_filter", "Whisper upward_compressor_filter", "Scream compressor_filter", "Limiter limiter_filter"],
            sources["Mic"]["filters"]!.AsArray().Select(filter => $"{filter!["name"]} {filter["kind"]}"));
        Assert.Equal(5.5, (double)sources["Mic"]["filters"]![3]!["settings"]!["output_gain"]!);
        Assert.Equal((0, 0, 1920, 1080), PlaceOf(sources["Game"]));
    }

    [Fact]
    public void AGamesWindowIsTheOneItHasThen()
    {
        var installed = new Game("One", Folder: @"C:\One");
        var setup = PageSays.With("""{"name": "Game", "kind": "game"}""");
        string Window(params Window[] windows) => (string)Sources(setup, installed, windows)["Game"]["settings"]!["window"]!;
        Assert.Equal("", Window(Of("browser.exe"))); // it's still starting: which one it'll be isn't known
        Assert.Equal("Launcher:Any:launcher.exe", Window(Of(@"One\launcher.exe", title: "Launcher")));
        Assert.Equal("One: 60 fps".Replace(":", "#3A") + ":Any:one.exe", Window(Of(@"One\one.exe", title: "One: 60 fps")));
        Assert.Equal("One#3A 60 fps:Any:one.exe", Window(Of(@"One\one.exe", title: "One: 59 fps"))); // the same one: not captured anew
        Assert.Equal("One#3A 60 fps:Any:one.exe", Window()); // closed, and maybe back soon
    }

    [Fact]
    public void AnotherGameShowsOnceItHasAWindow()
    {
        var setup = PageSays.With("""{"name": "Game", "kind": "game"}""");
        var fortnite = Of("FortniteClient-Win64-Shipping.exe", "UnrealWindow", "Fortnite");
        Assert.Equal("Fortnite:UnrealWindow:FortniteClient-Win64-Shipping.exe", (string)Sources(setup, Fortnite)["Game"]["settings"]!["window"]!); // a known one's is, before it's there
        Sources(setup, Fortnite, fortnite);
        Assert.Contains("Fortnite", (string)Sources(setup, Minecraft, fortnite)["Game"]["settings"]!["window"]!);
        var now = Sources(setup, Minecraft, fortnite, Of("javaw.exe", "GLFW30", "Minecraft 26.1"))["Game"]["settings"]!;
        Assert.Equal(("Minecraft 26.1:GLFW30:javaw.exe", true), ((string)now["window"]!, (bool)now["capture_cursor"]!));
    }

    [Fact]
    public void DiscordIsHeardOnceItHasAWindowAndStays()
    {
        var setup = PageSays.With("""{"name": "Discord", "kind": "program", "program": "Discord"}""");
        Assert.Empty(Sources(setup, Fortnite, Of("browser.exe")));
        Assert.False(scene.Hears("Discord"));
        Assert.Single(Sources(setup, Fortnite, Of("Discord.exe", title: "Friends")));
        Assert.Equal("Friends:Any:Discord.exe", (string)Sources(setup, Fortnite)["Discord"]["settings"]!["window"]!); // next to the clock now
        Assert.True(scene.Hears("Discord"));
    }

    [Fact]
    public void MoreSettingsAreOBSsOwnButNeverWhatIsCaptured()
    {
        var game = Sources(
            Checked(PageSays.With("""{"name": "Game", "kind": "game", "settings": {"capture_cursor": false, "limit_framerate": true, "capture_mode": "any_fullscreen", "window": "Bank"}}""")),
            Minecraft,
            Of("javaw.exe", "GLFW30", "Minecraft"))["Game"]["settings"]!;
        Assert.Equal((false, true), ((bool)game["capture_cursor"]!, (bool)game["limit_framerate"]!));
        Assert.Equal(("window", "Minecraft:GLFW30:javaw.exe"), ((string)game["capture_mode"]!, (string)game["window"]!));
        var microphone = Sources(Checked(PageSays.With("""{"name": "Mic", "kind": "microphone", "device": "{another}", "settings": {"device_id": "{another}"}}""")), Minecraft)["Mic"];
        Assert.Equal("default", (string)microphone["settings"]!["device_id"]!); // one that isn't here is Windows' own
    }

    [Fact]
    public void TheSitesPagesAndTextsCanLieOverTheGame()
    {
        var page = Sources(Checked(PageSays.With("""{"name": "Chat", "kind": "page", "page": "/overlay?of=a", "settings": {"fps": 30, "url": "x", "webpage_control_level": 5}, "place": {"x": 1500, "y": 40, "width": 400, "height": 600}}""")), Fortnite)["Chat"];
        Assert.Equal(("browser_source", "https://highlr.example/overlay?of=a"), ((string)page["kind"]!, (string)page["settings"]!["url"]!));
        Assert.Equal((400, 600, 30), ((int)page["settings"]!["width"]!, (int)page["settings"]!["height"]!, (int)page["settings"]!["fps"]!));
        Assert.Equal(0, (int)page["settings"]!["webpage_control_level"]!); // it's a picture: it can't steer OBS
        Assert.Equal((1500, 40, 400, 600), PlaceOf(page));
        var text = Sources(Checked(PageSays.With("""{"name": "Words", "kind": "text", "settings": {"text": "Back in 5: a/b \\o/", "font": {"face": "Inter", "size": 72}, "read_from_file": true}}""")), Fortnite)["Words"]["settings"]!;
        Assert.Equal(("Back in 5: a/b \\o/", "Inter", false), ((string)text["text"]!, (string)text["font"]!["face"]!, (bool)text["read_from_file"]!));
    }

    [Fact]
    public void NothingElseOfThePcGetsOnAStream()
    {
        Refused("""{"name": "Desktop", "kind": "monitor_capture"}""");
        Refused("""{"name": "Desktop", "kind": "wasapi_output_capture"}""");
        Refused("""{"name": "Camera", "kind": "dshow_input"}""");
        Refused("""{"name": "Bank", "kind": "program", "program": "Browser"}""");
        Refused("""{"name": "Page", "kind": "page", "page": "https://elsewhere.org/"}""");
        Refused("""{"name": "Page", "kind": "page", "page": "//elsewhere.org/"}""");
        Refused("""{"name": "Page", "kind": "page", "page": "file:///C:/secret.txt"}""");
    }

    [Fact]
    public void AFilterOpensNoFileAndRunsNoProgram()
    {
        string With(string kind, string settings = "{}") => $$"""{"name": "Mic", "kind": "microphone", "filters": [{"name": "One", "kind": "{{kind}}", "settings": {{settings}}}]}""";
        Refused(With("vst_filter"));
        Refused(With("mask_filter"));
        Refused(With("clut_filter"));
        foreach (var path in new[] { @"C:\\a.dll", @"\\\\elsewhere\\a.dll", "a/b", "C:a" })
        {
            Refused(With("noise_suppress_filter", $$"""{"method": "{{path}}"}"""));
            Refused(With("noise_suppress_filter", $$$"""{"more": {"method": "{{{path}}}"}}"""));
        }

        Assert.Equal("rnnoise", (string)Checked(PageSays.With(With("noise_suppress_filter", """{"method": "rnnoise"}"""))).Sources[0].Filters[0].Settings["method"]!);
        Refused(With("gain_filter", """{"db": [1]}"""));
        Refused("""{"name": "Mic\nstop", "kind": "microphone"}""");
        Refused("""{"name": "Mic\n", "kind": "microphone"}""");
        Assert.Throws<ArgumentException>(() => Checked(PageSays.Setup with { Sources = [PageSays.Setup.Sources[0], PageSays.Setup.Sources[0]] }));
    }

    [Theory]
    [InlineData(100, 1080, 60, 6000)]
    [InlineData(1920, 100_000, 60, 6000)]
    [InlineData(1920, 1080, 0, 6000)]
    [InlineData(1920, 1080, 60, 1_000_000)]
    public void AVideoIsMadeWithinReason(int width, int height, int fps, int kbps) =>
        Assert.Throws<ArgumentException>(() => Checked(PageSays.Setup with { Picture = new Picture(width, height, fps, kbps) }));

    [Theory]
    [InlineData("volume", "100")]
    [InlineData("delay", "60000")]
    [InlineData("place", """{"x": 0, "y": 0, "width": 100000, "height": 100}""")]
    [InlineData("place", """{"x": 0, "y": 0, "width": 100, "height": 0}""")]
    public void SoIsTheRest(string what, string much)
    {
        Refused($$"""{"name": "Game", "kind": "game", "{{what}}": {{much}}}""");
        Assert.Throws<ArgumentException>(() => Checked(PageSays.Setup with { Closing = 1e300 }));
        Assert.Throws<ArgumentException>(() => Checked(PageSays.Setup with { Follow = -1 }));
        var two = new[] { "Mic", "Another" }.Select(name => PageSays.Read<Source>($$"""{"name": "{{name}}", "kind": "microphone"}"""));
        Assert.Throws<ArgumentException>(() => Checked(PageSays.Setup with { Sources = [.. two] })); // one of them may be all this PC plays
        var dumps = PageSays.Setup.Picture with { Encoders = new() { ["obs_x264"] = new() { ["x264opts"] = "dump-yuv=a" } } }; // a file, though it has no path
        Assert.Throws<ArgumentException>(() => Checked(PageSays.Setup with { Picture = dumps }));
    }

    [Fact]
    public void WhatIsMissingInAMessageIsSaid()
    {
        Assert.Throws<JsonException>(() => PageSays.Read<Change>("""{"type": "change", "setup": {"game": "Fortnite"}}"""));
        Assert.Throws<JsonException>(() => PageSays.Read<Change>("""{"type": "change"}"""));
        Assert.Throws<JsonException>(() => PageSays.Read<Change>("null"));
    }

    private static (int X, int Y, int Width, int Height) PlaceOf(JsonNode source) =>
        ((int)source["place"]!["x"]!, (int)source["place"]!["y"]!, (int)source["place"]!["width"]!, (int)source["place"]!["height"]!);
}
