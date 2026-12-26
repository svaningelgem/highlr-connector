using System.IO.Compression;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text.Json;
using Xunit;

namespace Highlr.Tests;

public sealed class ObsTests : IDisposable
{
    private static readonly Cast Cast = new("rtmps://highlr.example:1936/live", "0123456789abcdef0123456789abcdef", Library.Known[1], new Microphone("Headset", "{mic}"), 6);
    private readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    [Fact]
    public async Task ObsIsDownloadedCheckedAndPutInPlaceOfAnOlderOne()
    {
        scratch.Write("obs-1.0/unpacked");
        var zip = Zip(("bin/64bit/obs64.exe", "a program"));
        var obs = new ObsFolder(scratch.Folder, new ObsBuild("2.0", "https://example.com/obs.zip", Convert.ToHexStringLower(SHA256.HashData(zip))));
        var far = new Far();
        Assert.False(obs.Ready);
        await obs.GetAsync(Gives(zip), far);
        Assert.True(obs.Ready);
        Assert.Equal("a program", File.ReadAllText(obs.Exe));
        Assert.Equal(100, far.Last);
        Assert.Equal(["obs-2.0"], Directory.EnumerateFileSystemEntries(scratch.Folder).Select(Path.GetFileName));
        File.Delete(obs.Exe);
        Assert.False(obs.Ready);
    }

    [Fact]
    public async Task ADownloadThatIsNotWhatObsPublishedIsNotUsed()
    {
        var obs = new ObsFolder(scratch.Folder, new ObsBuild("2.0", "https://example.com/obs.zip", new string('0', 64)));
        await Assert.ThrowsAsync<InvalidDataException>(() => obs.GetAsync(Gives(Zip(("bin/64bit/obs64.exe", "not theirs"))), new Far()));
        Assert.False(obs.Ready);
        Assert.Empty(Directory.EnumerateFileSystemEntries(scratch.Folder));
    }

    [Theory]
    [InlineData("obs_nvenc_h264_tex,h264_texture_amf,obs_x264", @"PCI\VEN_1002&DEV_164E&SUBSYS_1", @"PCI\VEN_10DE&DEV_2684&SUBSYS_2")]
    [InlineData("obs_qsv11_v2,obs_x264", @"PCI\VEN_8086&DEV_A780&SUBSYS_1")]
    [InlineData("obs_x264", @"ROOT\BasicDisplay\0000")]
    public void TheGraphicsCardsOwnEncoderIsTriedFirst(string encoders, params string[] cards) =>
        Assert.Equal(encoders.Split(','), Encoder.For(cards).Select(encoder => encoder.Id));

    [Fact]
    public void ObsIsSetUpForTheStreamAndNothingElse()
    {
        scratch.Write("config/obs-studio/.sentinel/run_1");
        ObsSettings.Write(scratch.Folder, Cast, Encoder.For([]).Single(), "a-pipe");
        var config = scratch.At("config/obs-studio");
        JsonElement Read(string path) => JsonDocument.Parse(File.ReadAllText(Path.Combine(config, path))).RootElement;

        var service = Read(@"basic\profiles\Highlr\service.json").GetProperty("settings");
        Assert.Equal((Cast.Server, Cast.Key), (service.GetProperty("server").GetString(), service.GetProperty("key").GetString()));
        Assert.Equal(12000, Read(@"basic\profiles\Highlr\streamEncoder.json").GetProperty("bitrate").GetInt32());
        Assert.Contains("Encoder=obs_x264", File.ReadAllLines(Path.Combine(config, @"basic\profiles\Highlr\basic.ini")));
        Assert.Contains("ProfileDir=Highlr", File.ReadAllLines(Path.Combine(config, "user.ini")));
        Assert.False(Directory.Exists(Path.Combine(config, ".sentinel")));

        var script = Read(@"basic\scenes\Highlr.json").GetProperty("modules").GetProperty("scripts-tool")[0];
        Assert.Equal("a-pipe", script.GetProperty("settings").GetProperty("pipe").GetString());
        Assert.Contains("function script_load", File.ReadAllText(script.GetProperty("path").GetString()!));

        var sources = Read(@"basic\scenes\Highlr.json").GetProperty("sources").EnumerateArray().ToDictionary(source => source.GetProperty("name").GetString()!);
        Assert.Equal(["Highlr", "Game", "Game sound", "Mic"], sources.Keys);
        Assert.Equal("Minecraft:GLFW30:javaw.exe", sources["Game"].GetProperty("settings").GetProperty("window").GetString());
        Assert.Equal("Minecraft:GLFW30:javaw.exe", sources["Game sound"].GetProperty("settings").GetProperty("window").GetString());
        Assert.Equal("{mic}", sources["Mic"].GetProperty("settings").GetProperty("device_id").GetString());
        Assert.Equal(6, sources["Mic"].GetProperty("filters")[0].GetProperty("settings").GetProperty("db").GetDouble());
        Assert.Equal(
            sources.Values.Skip(1).Select(source => source.GetProperty("uuid").GetString()),
            sources["Highlr"].GetProperty("settings").GetProperty("items").EnumerateArray().Select(item => item.GetProperty("source_uuid").GetString()));
    }

    [Fact]
    public void AStreamBeginsTheWayTheLastOneWasSet()
    {
        ObsSettings.Write(scratch.Folder, Cast with { Quieter = 12.5, Quality = 8000 }, Encoder.For([]).Single(), "a-pipe");
        JsonElement Read(string path) => JsonDocument.Parse(File.ReadAllText(Path.Combine(scratch.At("config/obs-studio/basic"), path))).RootElement;
        Assert.Equal(8000, Read(@"profiles\Highlr\streamEncoder.json").GetProperty("bitrate").GetInt32());
        var sources = Read(@"scenes\Highlr.json").GetProperty("sources").EnumerateArray().ToDictionary(source => source.GetProperty("name").GetString()!);
        Assert.Equal(-12.5, sources["Game sound"].GetProperty("filters")[0].GetProperty("settings").GetProperty("db").GetDouble());
    }

    [Fact]
    public void AVoiceThatIsTooLoudIsHeldBackAfterItsGain()
    {
        ObsSettings.Write(scratch.Folder, Cast, Encoder.For([]).Single(), "a-pipe");
        var scene = JsonDocument.Parse(File.ReadAllText(scratch.At("config/obs-studio/basic/scenes/Highlr.json"))).RootElement;
        var microphone = scene.GetProperty("sources").EnumerateArray().Single(source => source.GetProperty("name").GetString() == "Mic");
        Assert.Equal(["gain_filter", "limiter_filter"], microphone.GetProperty("filters").EnumerateArray().Select(filter => filter.GetProperty("id").GetString()));
    }

    [Fact]
    public void AVoiceIsEvenedOutBetweenItsGainAndWhatHoldsItBack()
    {
        ObsSettings.Write(scratch.Folder, Cast with { Even = true }, Encoder.For([]).Single(), "a-pipe");
        var scene = JsonDocument.Parse(File.ReadAllText(scratch.At("config/obs-studio/basic/scenes/Highlr.json"))).RootElement;
        var filters = scene.GetProperty("sources").EnumerateArray().Single(source => source.GetProperty("name").GetString() == "Mic").GetProperty("filters").EnumerateArray().ToList();
        Assert.Equal(
            ["gain_filter", "expander_filter", "upward_compressor_filter", "compressor_filter", "limiter_filter"],
            filters.Select(filter => filter.GetProperty("id").GetString()));
        Assert.Equal(filters.Count, filters.Select(filter => filter.GetProperty("uuid").GetString()).Distinct().Count());
        Assert.Equal(
            Evener.Order,
            string.Join(' ', filters[1..^1].Select(filter => $"{filter.GetProperty("name")} {filter.GetProperty("id")} {filter.GetProperty("settings").GetRawText()}")));
    }

    [Theory]
    [InlineData(-19, 6.8)] // talking, all in one tone
    [InlineData(-39, 16.3)] // a whisper
    [InlineData(0, -10.7)] // a scream
    [InlineData(-57, -12.5)] // a room's noise
    public void AWhisperGoesUpAScreamGoesDown(double peak, double change)
    {
        var (evener, loudest) = (new Evener(48000), 0.0);
        for (var n = 0; n < 48000; n++)
        {
            var sample = evener.Next(Math.Pow(10, peak / 20) * Math.Sin(2 * Math.PI * 440 * n / 48000));
            loudest = n < 40000 ? 0 : Math.Max(loudest, Math.Abs(sample)); // it takes a moment
        }

        Assert.InRange((20 * Math.Log10(loudest)) - peak, change - 0.5, change + 0.5);
    }

    [Fact]
    public async Task AnInstalledGameHasNoWindowToCaptureUntilItShows()
    {
        ObsSettings.Write(scratch.Folder, Cast with { Game = new Game("One", Folder: @"D:\One") }, Encoder.For([]).Single(), "a-pipe");
        var scene = await File.ReadAllTextAsync(scratch.At("config/obs-studio/basic/scenes/Highlr.json"), TestContext.Current.CancellationToken);
        Assert.Contains("\"window\":\"\"", scene);
    }

    [Fact]
    public async Task ObsSaysHowTheStreamGoesAndHearsWhatToDo()
    {
        var token = TestContext.Current.CancellationToken;
        using var link = new ObsLink();
        var first = link.NextAsync();
        var obs = new NamedPipeClientStream(".", link.Name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await obs.ConnectAsync(token);
        using var hears = new StreamReader(obs);
        var says = new StreamWriter(obs) { AutoFlush = true };
        await says.WriteAsync("0 0 0 0 0\n1 1 5000000000 2 600\n");
        Assert.Equal(new Status(false, false, 0, 0, 0), await first);
        Assert.Equal(new Status(true, true, 5_000_000_000, 2, 600), await link.NextAsync());

        await link.LouderAsync(11.5);
        await link.CaptureAsync(new Window(1, 2, @"C:\one.exe", "Any", "One:\nstop", 0));
        await link.StopAsync();
        Assert.Equal("gain 11.5", await hears.ReadLineAsync(token));
        Assert.Equal("window One#3A stop:Any:one.exe", await hears.ReadLineAsync(token));
        Assert.Equal("stop", await hears.ReadLineAsync(token));

        await obs.DisposeAsync();
        Assert.Null(await link.NextAsync());
    }

    [Fact]
    public async Task ObsSaysHowLoudTheMicrophoneIsBesideHowTheStreamGoes()
    {
        using var link = new ObsLink();
        var heard = new List<double>();
        link.Heard += heard.Add;
        var first = link.NextAsync();
        await using var obs = new NamedPipeClientStream(".", link.Name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await obs.ConnectAsync(TestContext.Current.CancellationToken);
        await obs.WriteAsync("mic 50000\n0 0 0 0 0\nmic 0\nmic 100000\n1 0 10 0 1\n"u8.ToArray(), TestContext.Current.CancellationToken);
        Assert.Equal(new Status(false, false, 0, 0, 0), await first);
        Assert.Equal([0.5], heard);
        Assert.Equal(new Status(true, false, 10, 0, 1), await link.NextAsync());
        Assert.Equal([0.5, 0, 1], heard);
    }

    [Fact]
    public async Task AnotherGamesCursorShowsOrNot()
    {
        using var link = new ObsLink();
        var first = link.NextAsync();
        await using var obs = new NamedPipeClientStream(".", link.Name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await obs.ConnectAsync(TestContext.Current.CancellationToken);
        await obs.WriteAsync("1 0 0 0 0\n"u8.ToArray(), TestContext.Current.CancellationToken);
        await first;
        await link.CursorAsync(true);
        await link.CursorAsync(false);
        using var hears = new StreamReader(obs);
        Assert.Equal("cursor 1", await hears.ReadLineAsync(TestContext.Current.CancellationToken));
        Assert.Equal("cursor 0", await hears.ReadLineAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DiscordIsHeardOrNot()
    {
        using var link = new ObsLink();
        var first = link.NextAsync();
        await using var obs = new NamedPipeClientStream(".", link.Name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await obs.ConnectAsync(TestContext.Current.CancellationToken);
        await obs.WriteAsync("1 0 0 0 0\n"u8.ToArray(), TestContext.Current.CancellationToken);
        await first;
        await link.DiscordAsync(new Window(1, 2, @"C:\Discord\Discord.exe", "Chrome_WidgetWin_1", "#general | Friends", 0));
        await link.DiscordAsync(null);
        using var hears = new StreamReader(obs);
        Assert.Equal("discord #22general | Friends:Chrome_WidgetWin_1:Discord.exe", await hears.ReadLineAsync(TestContext.Current.CancellationToken));
        Assert.Equal("discord ", await hears.ReadLineAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ObsHearsWhatIsSetAnotherWayDuringTheStream()
    {
        using var link = new ObsLink();
        var first = link.NextAsync();
        await using var obs = new NamedPipeClientStream(".", link.Name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await obs.ConnectAsync(TestContext.Current.CancellationToken);
        await obs.WriteAsync("1 0 0 0 0\n"u8.ToArray(), TestContext.Current.CancellationToken);
        await first;
        var other = Cast with { Muted = true, Microphone = Microphone.Default, Gain = 2.5, Quieter = 12.5, Quality = 8000 };
        await link.ChangeAsync(Cast, other);
        await link.ChangeAsync(other, other with { Game = Library.Known[0] });
        await link.ChangeAsync(other, other with { Muted = false });
        await link.StopAsync();
        using var hears = new StreamReader(obs);
        foreach (var order in new[] { "muted 1", "mic default", "gain 2.5", "quieter 12.5", "quality 8000", "muted 0", "stop" })
        {
            Assert.Equal(order, await hears.ReadLineAsync(TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task AVoiceIsEvenedOutOrNotDuringTheStream()
    {
        using var link = new ObsLink();
        var first = link.NextAsync();
        await using var obs = new NamedPipeClientStream(".", link.Name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await obs.ConnectAsync(TestContext.Current.CancellationToken);
        await obs.WriteAsync("1 0 0 0 0\n"u8.ToArray(), TestContext.Current.CancellationToken);
        await first;
        await link.ChangeAsync(Cast, Cast with { Even = true });
        await link.ChangeAsync(Cast with { Even = true }, Cast);
        using var hears = new StreamReader(obs);
        Assert.Equal($"even {Evener.Order}", await hears.ReadLineAsync(TestContext.Current.CancellationToken));
        Assert.Equal("even ", await hears.ReadLineAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ASecondObsIsNotStarted()
    {
        var streamer = new Streamer(new ObsFolder(scratch.Folder, ObsBuild.Current), _ => [new Window(1, 2, @"C:\Program Files\obs-studio\bin\64bit\obs64.exe", "Qt", "OBS", 0)]);
        await streamer.StartAsync(Cast, []);
        Assert.Null(streamer.Now);
        Assert.Contains("Another OBS is open", streamer.Error);
    }

    private static byte[] Zip(params (string Path, string Content)[] files)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            foreach (var (path, content) in files)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open());
                writer.Write(content);
            }
        }

        return stream.ToArray();
    }

    private static HttpClient Gives(byte[] body) => new(new Handler(body));

    private sealed class Handler(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
            Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(body) });
    }

    private sealed class Far : IProgress<double>
    {
        public double Last { get; private set; }

        public void Report(double value) => Last = value;
    }
}
