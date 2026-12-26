using System.Text.Json;
using Xunit;

namespace Highlr.Tests;

/// <summary>OBS's filters, worked out by the app itself before there's an OBS.</summary>
public sealed class LoudnessTests
{
    /// <summary>How much louder a tone of that peak (dB) comes out, once the filters have settled.</summary>
    private static double Change(double peak, params Filter[] filters)
    {
        var (through, loudest) = (Loudness.Through(filters, 48000), 0.0);
        for (var n = 0; n < 48000; n++)
        {
            var sample = through(Math.Pow(10, peak / 20) * Math.Sin(2 * Math.PI * 440 * n / 48000));
            loudest = n < 40000 ? 0 : Math.Max(loudest, Math.Abs(sample));
        }

        return (20 * Math.Log10(loudest)) - peak;
    }

    private static Filter Of(string kind, string settings = "{}") => new("One", kind) { Settings = PageSays.Read<System.Text.Json.Nodes.JsonObject>(settings) };

    // the numbers are what OBS's own code makes of such a tone. What it is on the whole, which some go by, is 3 dB under its peak
    [Theory]
    [InlineData("gain_filter", """{"db": 6.5}""", -20, 6.5)]
    [InlineData("limiter_filter", "{}", 0, -6)] // held at once
    [InlineData("limiter_filter", """{"threshold": -10}""", -12, 0)]
    [InlineData("compressor_filter", "{}", 0, -15.2)] // over -18, one dB of ten is left
    [InlineData("compressor_filter", """{"threshold": -20, "ratio": 2, "output_gain": 3}""", -10, -1.4)]
    [InlineData("expander_filter", "{}", -47, -10)] // under -40, twice as far
    [InlineData("expander_filter", "{}", -30, 0)]
    [InlineData("upward_compressor_filter", "{}", -37, 10)] // under -20, half as far
    [InlineData("upward_compressor_filter", "{}", -54, 1.5)] // but nothing at -60
    [InlineData("noise_suppress_filter", "{}", -20, 0)] // not known here: left as it is
    public void EachDoesWhatOBSsOwnDoes(string kind, string settings, double peak, double change) => Assert.InRange(Change(peak, Of(kind, settings)), change - 0.1, change + 0.1);

    [Theory]
    [InlineData(-16, 6.8)] // talking, all in one tone; the page's gain takes 3 dB off first
    [InlineData(-36, 16.3)] // a whisper
    [InlineData(3, -10.7)] // a scream
    [InlineData(-54, -12.5)] // a room's noise
    public void AVoiceIsEvenedOutAsThePageSays(double peak, double change) =>
        Assert.InRange(Change(peak, PageSays.Setup.Sources[2].Filters), change - 3 - 0.5, change - 3 + 0.5);

    [Fact]
    public async Task AMicrophoneThatIsNotThereIsSilentUntilNobodyListens()
    {
        var (asked, told) = (0, new Told());
        await Ear.ListenAsync(() => asked++ < 1 ? new Source("Mic", "microphone") { Device = "{0.0.1.00000000}.{not there}" } : null, told);
        Assert.Equal([0], told.Heard);
    }

    [Fact]
    public void ThePageHearsHowLoudEverythingIs() => Assert.Equal(
        """{"db":{"Mic":-20,"Game sound":-100,"Discord":-100},"type":"level"}""",
        JsonSerializer.Serialize(Level.Of(new Dictionary<string, double> { ["Mic"] = 0.1, ["Game sound"] = 0, ["Discord"] = double.NaN }), MainWindow.Json));

    private sealed class Told : IProgress<double>
    {
        public List<double> Heard { get; } = [];

        public void Report(double value) => Heard.Add(value);
    }
}
