using System.Globalization;
using System.IO.Compression;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Highlr.Tests;

public sealed class ObsTests : IDisposable
{
    private static readonly Cast Cast = new("rtmps://highlr.example:1936/live", PageSays.Key, Library.Known[1], PageSays.Setup);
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
        Assert.Equal(8000, Read(@"basic\profiles\Highlr\streamEncoder.json").GetProperty("bitrate").GetInt32());
        Assert.Contains("Encoder=obs_x264", File.ReadAllLines(Path.Combine(config, @"basic\profiles\Highlr\basic.ini")));
        Assert.Contains("ProfileDir=Highlr", File.ReadAllLines(Path.Combine(config, "user.ini")));
        Assert.False(Directory.Exists(Path.Combine(config, ".sentinel")));

        var script = Read(@"basic\scenes\Highlr.json").GetProperty("modules").GetProperty("scripts-tool")[0];
        Assert.Equal("a-pipe", script.GetProperty("settings").GetProperty("pipe").GetString());
        Assert.Contains("function script_load", File.ReadAllText(script.GetProperty("path").GetString()!));

        // the scene is empty: the script fills it with what it's told
        var scene = Assert.Single(Read(@"basic\scenes\Highlr.json").GetProperty("sources").EnumerateArray());
        Assert.Equal(("Highlr", "scene", 0), (scene.GetProperty("name").GetString(), scene.GetProperty("id").GetString(), scene.GetProperty("settings").GetProperty("items").GetArrayLength()));
    }

    [Fact]
    public void TheVideoIsMadeAsThePageSays()
    {
        var picture = new Picture(1280, 720, 30, 4500) { Encoders = new() { ["obs_x264"] = PageSays.Read<JsonObject>("""{"preset": "faster", "bf": 2}"""), ["another"] = [] } };
        ObsSettings.Write(scratch.Folder, Cast with { Setup = Cast.Setup with { Picture = picture } }, Encoder.For([]).Single(), "a-pipe");
        var profile = scratch.At("config/obs-studio/basic/profiles/Highlr");
        Assert.Empty(new[] { "BaseCX=1280", "BaseCY=720", "OutputCX=1280", "OutputCY=720", "FPSType=1", "FPSInt=30" }.Except(File.ReadAllLines(Path.Combine(profile, "basic.ini"))));
        var encoder = JsonDocument.Parse(File.ReadAllText(Path.Combine(profile, "streamEncoder.json"))).RootElement;
        Assert.Equal(("faster", 2, 4500), (encoder.GetProperty("preset").GetString(), encoder.GetProperty("bf").GetInt32(), encoder.GetProperty("bitrate").GetInt32()));
        Assert.Equal("CBR", encoder.GetProperty("rate_control").GetString());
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

        await link.SceneAsync("""{"sources":[]}""");
        await link.SceneAsync("""{"sources":[]}"""); // it's like that already
        await link.SceneAsync("""{"sources":[1]}""");
        await link.BitrateAsync(8000);
        await link.StopAsync();
        foreach (var order in new[] { """scene {"sources":[]}""", """scene {"sources":[1]}""", "bitrate 8000", "stop" })
        {
            Assert.Equal(order, await hears.ReadLineAsync(token));
        }

        await obs.DisposeAsync();
        Assert.Null(await link.NextAsync());
    }

    [Fact]
    public async Task ObsSaysHowLoudEverythingIsAndWhatItCouldNotDoBetweenTheRest()
    {
        using var link = new ObsLink();
        var heard = new List<string>();
        link.Heard += loudest => heard.Add(string.Join(" ", loudest.Select(one => string.Create(CultureInfo.InvariantCulture, $"{one.Key}={one.Value}"))));
        var first = link.NextAsync();
        await using var obs = new NamedPipeClientStream(".", link.Name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await obs.ConnectAsync(TestContext.Current.CancellationToken);
        await obs.WriteAsync(
            "loud {\"Mic\":50000,\"Game sound\":1}\n0 0 0 0 0\nloud {}\nwrong OBS has no nvidia_audiofx_filter here\nloud {\"Mic\":100000}\n1 0 10 0 1\n"u8.ToArray(), TestContext.Current.CancellationToken);
        Assert.Equal(new Status(false, false, 0, 0, 0), await first);
        Assert.Equal(["Mic=0.5 Game sound=1E-05"], heard);
        Assert.Equal(new Status(true, false, 10, 0, 1), await link.NextAsync());
        Assert.Equal(["Mic=0.5 Game sound=1E-05", "", "Mic=1"], heard);
        Assert.Equal("OBS has no nvidia_audiofx_filter here", link.Trouble);
        await link.SceneAsync("{}");
        Assert.Equal("", link.Trouble);
    }

    [Fact]
    public async Task ASecondObsIsNotStarted()
    {
        var streamer = new Streamer(
            new ObsFolder(scratch.Folder, ObsBuild.Current), PageSays.Site, _ => [new Window(1, 2, @"C:\Program Files\obs-studio\bin\64bit\obs64.exe", "Qt", "OBS", 0)]);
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
