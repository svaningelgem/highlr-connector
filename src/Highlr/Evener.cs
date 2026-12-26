using System.Text.Json;

namespace Highlr;

/// <summary>One of OBS's own filters on the microphone: its name (a word), its kind, how it's set.</summary>
public sealed record Filter(string Name, string Kind, Dictionary<string, object> Settings);

/// <summary>
/// What evens out a voice: a whisper comes out some 13 dB louder, a scream some 15 dB softer, talking about as loud as it is. What's softer than a
/// whisper goes down first, or a room's noise would come up along with one.
///
/// OBS does it, with filters of its own (<see cref="Filters"/>). Before a stream there's no OBS: the same is done here then, a sample at a time, for
/// the page to show how loud that makes the microphone (<see cref="Ear"/>).
/// </summary>
internal sealed class Evener(double rate)
{
    private const double RoomUnder = -42, RoomTimes = 2; // what's softer than that (dB) ends up so many times as far under it
    private const double WhisperUnder = -15, WhisperKept = 0.4; // what's softer than that keeps so much of its distance to it
    private const double ScreamOver = -18, ScreamTimes = 10; // of what's louder than that, one dB of so many is left
    private const double Louder = 5.5; // what all this takes from talking, given back
    private const double Knee = 10, Bottom = -60; // OBS's: how gently a whisper's part begins, and under what level it does nothing

    // how fast each follows the voice, up and down (ms)
    private static readonly (int Up, int Down) RoomPace = (10, 100), WhisperPace = (100, 100), ScreamPace = (3, 200);

    private readonly Pace roomPace = new(rate, RoomPace), whisperPace = new(rate, WhisperPace), screamPace = new(rate, ScreamPace);
    private readonly double average = Math.Pow(2, -100 / rate);
    private double room, roomGain, whisper, whisperGain, scream;

    /// <summary>The filters, in their order: after the microphone's gain, before what holds it back.</summary>
    public static IReadOnlyList<Filter> Filters { get; } =
    [
        new("Room", "expander_filter", Set(RoomUnder, RoomTimes, RoomPace)),
        new("Whisper", "upward_compressor_filter", Set(WhisperUnder, WhisperKept, WhisperPace)),
        new("Scream", "compressor_filter", new(Set(ScreamOver, ScreamTimes, ScreamPace)) { ["output_gain"] = Louder }),
    ];

    /// <summary>The filters as the script in OBS takes them.</summary>
    public static string Order { get; } = string.Join(' ', Filters.Select(filter => $"{filter.Name} {filter.Kind} {JsonSerializer.Serialize(filter.Settings)}"));

    /// <summary>What becomes of the next sample.</summary>
    public double Next(double sample)
    {
        roomGain = roomPace.Go(roomGain, Math.Min(0, (Heard(ref room, sample) - RoomUnder) * (RoomTimes - 1)));
        sample *= Ratio(roomGain);
        whisperGain = whisperPace.Go(whisperGain, Lift(Heard(ref whisper, sample)));
        sample *= Ratio(whisperGain);
        scream = screamPace.Go(scream, Math.Abs(sample));
        return sample * Ratio(Math.Min(0, (ScreamOver - Decibels(scream)) * (1 - (1 / ScreamTimes))) + Louder);
    }

    private static Dictionary<string, object> Set(double threshold, double ratio, (int Up, int Down) pace) =>
        new() { ["threshold"] = threshold, ["ratio"] = ratio, ["attack_time"] = pace.Up, ["release_time"] = pace.Down };

    /// <summary>How much louder a voice of that level goes (dB): the softer the more, then less again, down to OBS's bottom.</summary>
    private static double Lift(double level) => (1 - WhisperKept) * (
        level <= (WhisperUnder + Bottom) / 2 ? Math.Max(0, level - Bottom)
        : level <= WhisperUnder - (Knee / 2) ? WhisperUnder - level
        : level < WhisperUnder + (Knee / 2) ? Math.Pow(WhisperUnder + (Knee / 2) - level, 2) / (2 * Knee)
        : 0);

    private static double Ratio(double decibels) => Math.Pow(10, decibels / 20);

    private static double Decibels(double sample) => 20 * Math.Log10(Math.Max(sample, 1e-10));

    /// <summary>How loud it is over the last 10 ms or so.</summary>
    private double Heard(ref double squares, double sample)
    {
        squares = (average * squares) + ((1 - average) * sample * sample);
        return Decibels(Math.Sqrt(squares));
    }

    private sealed class Pace(double rate, (int Up, int Down) milliseconds)
    {
        private readonly double up = Math.Exp(-1000 / (rate * milliseconds.Up)), down = Math.Exp(-1000 / (rate * milliseconds.Down));

        public double Go(double from, double to) => to + ((to > from ? up : down) * (from - to));
    }
}
