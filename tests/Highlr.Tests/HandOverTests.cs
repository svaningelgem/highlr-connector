using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Highlr.Tests;

/// <summary>A stream that's on goes from one version of the app to another, and back when that doesn't work. A pipe and a program play OBS.</summary>
public sealed class HandOverTests : IDisposable
{
    /// <summary>What version 1.3 leaves for the next one: every later version has to understand this, so it stays as it is here.</summary>
    private const string Words = """
        {"cast": {"server": "rtmps://highlr.example:1936/live", "key": "0123456789abcdef0123456789abcdef",
                  "game": {"name": "Minecraft", "exe": "javaw.exe", "windowClass": "GLFW30", "folder": "", "start": "", "cursor": true},
                  "setup": {"game": "Fortnite", "sources": [
                      {"name": "Game", "kind": "game", "device": "", "program": "", "page": "", "settings": {}, "filters": [], "muted": false, "volume": 0, "delay": 0, "mono": false, "place": null},
                      {"name": "Discord", "kind": "program", "device": "", "program": "Discord", "page": "", "settings": {}, "muted": false, "volume": 0, "delay": 0, "mono": false, "place": null,
                       "filters": [{"name": "Gain", "kind": "gain_filter", "settings": {"db": -4}}]}],
                      "picture": {"width": 1920, "height": 1080, "fps": 60, "kbps": 8000, "encoders": {"obs_x264": {"preset": "faster"}}}, "follow": 5, "closing": 120}},
         "live": {"game": "Minecraft", "seconds": 754.2, "kbps": 8012.5, "dropped": 3, "frames": 45252, "reconnecting": false, "closing": 65.5, "trouble": ""},
         "began": 0, "bytes": 754000000, "quality": 8000,
         "seen": {"shown": {"name": "Minecraft", "exe": "javaw.exe", "windowClass": "GLFW30", "folder": "", "start": "", "cursor": true},
                  "exe": "javaw.exe", "window": "Minecraft 1.21:GLFW30:javaw.exe", "heard": {"Discord": "Friends - Discord:Chrome_WidgetWin_1:Discord.exe"}},
         "closing": {"shown": {"name": "Minecraft", "exe": "javaw.exe", "windowClass": "GLFW30", "folder": "", "start": "", "cursor": true}, "since": "00:11:39.7000000", "kept": false},
         "shown": true}
        """;

    private readonly Process given = Process.Start(new ProcessStartInfo("ping", "-n 100 127.0.0.1") { CreateNoWindow = true, RedirectStandardOutput = true })!;
    private readonly Process obs; // the same one: a version is done with its own once the stream is over
    private readonly ObsLink link = new();
    private readonly NamedPipeClientStream there;
    private readonly List<string> heard = [];
    private readonly CancellationTokenSource over = new();
    private readonly Scratch scratch = new();
    private volatile bool on = true, deaf;

    public HandOverTests() =>
        (there, obs) = (new NamedPipeClientStream(".", link.Name, PipeDirection.InOut, PipeOptions.Asynchronous), Process.GetProcessById(given.Id));

    public void Dispose()
    {
        over.Cancel();
        obs.Kill();
        obs.Dispose();
        there.Dispose();
        link.Dispose();
        scratch.Dispose();
    }

    [Fact]
    public async Task ThenItGoesOnAsIfNothingHappened()
    {
        var first = Version();
        await first.GoOnAsync(await OnAsync(754));
        first.Watch();
        Assert.InRange(first.Now!.Seconds, 754, 760);
        Assert.InRange(first.Now.Closing!.Value, 50, 65.5); // its game was closed: it still waits for that, as long as it would have
        Assert.True(first.Hears("Discord")); // it sits next to the clock now
        Assert.Equal("Minecraft", first.Setup!.Game); // it went over to that, from the one it began with: a page that changes this goes on with it
        Assert.Contains("Minecraft 1.21:GLFW30:javaw.exe", Assert.Single(heard));
        first.Change(Library.Known[1], PageSays.Setup with { Picture = PageSays.Setup.Picture with { Kbps = 5000 } });

        var all = new Dictionary<string, object>();
        await first.LetGoAsync(all);
        Assert.Null(first.Now);
        var second = Version();
        await second.GoOnAsync(all);
        second.Watch();
        Assert.False(obs.HasExited);
        Assert.Equal(("Minecraft", ""), (second.Now!.Game, second.Error));
        Assert.InRange(second.Now.Seconds, 754, 765);
        Assert.InRange(second.Now.Kbps, 1, 100_000); // no leap in it
        Assert.Equal(1, heard.Count(order => order == "bitrate 5000")); // asked of the first one
        second.KeepOn();
        await second.StopAsync();
        for (var i = 0; i < 100 && second.Now is not null; i++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.Equal((null, "", "stop"), (second.Now, second.Error, heard[^1]));
        Assert.True(obs.HasExited);
    }

    [Fact]
    public async Task OneThatCannotGoOnLeavesItAsItWas()
    {
        var all = await OnAsync(60);
        var broken = Version();
        await Assert.ThrowsAsync<JsonException>(() => broken.GoOnAsync(new Dictionary<string, object>(all) { ["stream"] = """{"cast": null}""" }));
        var worse = Version(_ => throw new NotSupportedException("a mistake in the new version")); // while it works on it
        await Assert.ThrowsAsync<NotSupportedException>(() => worse.GoOnAsync(all));
        Assert.Equal((null, null, false), (broken.Now, worse.Now, obs.HasExited));
        var late = Version();
        await late.GoOnAsync(all); // it hears OBS, but then something else goes wrong
        var old = Version();
        await old.GoOnAsync(all);
        old.Watch();
        await Task.Delay(500, TestContext.Current.CancellationToken);
        Assert.Equal("Minecraft", old.Now!.Game);
    }

    [Fact]
    public async Task OneThatStopsIsNotHandedOver()
    {
        var first = Version();
        await first.GoOnAsync(await OnAsync(60));
        first.Watch();
        await first.StopAsync();
        var all = new Dictionary<string, object>();
        await first.LetGoAsync(all);
        Assert.Equal((null, ""), (first.Now, all["error"]));
        Assert.Equal(["error"], all.Keys);
    }

    [Fact]
    public async Task AnObsThatDoesNotStopIsClosed()
    {
        deaf = true;
        var key = scratch.Write($"obs-{ObsBuild.Current.Version}/config/obs-studio/basic/profiles/Highlr/service.json", PageSays.Key);
        var app = Version();
        await app.GoOnAsync(await OnAsync(60));
        app.Watch();
        await app.StopAsync();
        for (var i = 0; i < 150 && app.Now is not null; i++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.Equal((null, true, false), (app.Now, obs.HasExited, File.Exists(key))); // nor does the stream key stay behind
    }

    [Fact]
    public void WhatOneVersionWritesTheNextReads()
    {
        var written = JsonSerializer.Serialize(JsonSerializer.Deserialize<SoFar>(Words, MainWindow.Json), MainWindow.Json);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Words), JsonNode.Parse(written)), written);
    }

    [Fact]
    public void AnOlderVersionFindsItsWayIntoANewerOne()
    {
        var program = typeof(Streamer).Assembly.GetType("Highlr.Program")!;
        Assert.NotNull(program.GetMethod("TakeOverAsync")!.CreateDelegate<Func<IReadOnlyDictionary<string, object>, Task>>());
        Assert.StartsWith($"{ObsBuild.Current.Version} ", (string)program.GetProperty("Kit")!.GetValue(null)!);
    }

    private Streamer Version(Func<bool, List<Window>>? windows = null) =>
        new(new ObsFolder(scratch.Folder, ObsBuild.Current), PageSays.Site, windows ?? (_ => [])) { Follows = _ => null };

    /// <summary>A stream that's on for so many seconds, as a version of the app left it.</summary>
    private async Task<Dictionary<string, object>> OnAsync(double seconds)
    {
        var token = TestContext.Current.CancellationToken;
        await Task.WhenAll(link.Pipe.WaitForConnectionAsync(token), there.ConnectAsync(token));
        _ = SaysAsync();
        _ = HearsAsync();
        var words = JsonNode.Parse(Words)!;
        words["began"] = Stopwatch.GetTimestamp() - (long)(seconds * Stopwatch.Frequency);
        words["live"]!["seconds"] = seconds;
        words["closing"]!["since"] = TimeSpan.FromSeconds(seconds - 54.5).ToString();
        return new() { ["error"] = "", ["stream"] = words.ToJsonString(), ["obs"] = given, ["pipe"] = link.Pipe, ["hears"] = link.Hears, ["job"] = new Together().Job };
    }

    private async Task SaysAsync()
    {
        try
        {
            await using var says = new StreamWriter(there, leaveOpen: true) { AutoFlush = true };
            for (long bytes = 754_000_000, frames = 45252; !obs.HasExited; bytes += 100_000, frames += 6)
            {
                await says.WriteAsync($"loud {{\"Mic\":50000}}\n{(on ? 1 : 0)} 0 {bytes} 3 {frames}\n");
                await Task.Delay(100, over.Token);
            }

            await there.DisposeAsync(); // that goes with it
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // it's over
        }
    }

    private async Task HearsAsync()
    {
        using var hears = new StreamReader(there, leaveOpen: true);
        try
        {
            while (await hears.ReadLineAsync(over.Token) is { } order)
            {
                heard.Add(order);
                if (order == "stop" && !deaf)
                {
                    on = false;
                    await Task.Delay(300, over.Token);
                    obs.Kill(); // as OBS closes
                }
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // it's over
        }
    }
}
