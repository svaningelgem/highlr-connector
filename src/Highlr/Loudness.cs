namespace Highlr;

/// <summary>
/// What OBS's filters make of how loud a microphone is, worked out here as OBS does it, a sample at a time: before a stream there's no OBS yet, and the page
/// shows how loud somebody would be on it (<see cref="Ear"/>).
/// </summary>
internal static class Loudness
{
    /// <summary>What becomes of each sample, through those filters. One that isn't here, against noise say, leaves it as it is.</summary>
    public static Func<double, double> Through(IEnumerable<Filter> filters, double rate)
    {
        var steps = filters.Select(filter => Step(filter, rate)).OfType<Func<double, double>>().ToArray();
        return sample => steps.Aggregate(sample, (now, step) => step(now));
    }

    // what a filter isn't told, OBS has its own number for
    private static Func<double, double>? Step(Filter filter, double rate)
    {
        return filter.Kind switch
        {
            "gain_filter" => Louder(Set("db", 0)),
            "compressor_filter" => Held(Set("threshold", -18), Set("ratio", 10), Pace(6, 60), Set("output_gain", 0)),
            "limiter_filter" => Held(Set("threshold", -6), double.PositiveInfinity, new(rate, 0.001, Set("release_time", 60)), 0),
            "expander_filter" => Moved(Lowered(Set("threshold", -40), Set("ratio", 2)), Pace(10, 50), rate, Set("output_gain", 0)),
            "upward_compressor_filter" => Moved(Lifted(Set("threshold", -20), Set("ratio", 0.5), Set("knee_width", 10)), Pace(10, 50), rate, Set("output_gain", 0)),
            _ => null,
        };

        double Set(string name, double otherwise) => filter.Settings.TryGetPropertyValue(name, out var value) ? value!.GetValue<double>() : otherwise;
        Pace Pace(double upwards, double downwards) => new(rate, Set("attack_time", upwards), Set("release_time", downwards));
    }

    private static Func<double, double> Louder(double decibels)
    {
        var ratio = Ratio(decibels);
        return sample => sample * ratio;
    }

    /// <summary>What's over the threshold is held back: of so many dB, one is left.</summary>
    private static Func<double, double> Held(double threshold, double ratio, Pace pace, double louder)
    {
        var level = 0.0;
        return sample =>
        {
            level = pace.Go(level, Math.Abs(sample));
            return sample * Ratio(Math.Min(0, (threshold - Decibels(level)) * (1 - (1 / ratio))) + louder);
        };
    }

    /// <summary>Louder or softer by how loud it was over the last 10 ms or so.</summary>
    private static Func<double, double> Moved(Func<double, double> gain, Pace pace, double rate, double louder)
    {
        var (average, squares, now) = (Math.Pow(2, -100 / rate), 0.0, 0.0);
        return sample =>
        {
            squares = (average * squares) + ((1 - average) * sample * sample);
            now = pace.Go(now, gain(Decibels(Math.Sqrt(squares))));
            return sample * Ratio(now + louder);
        };
    }

    /// <summary>Under the threshold it ends up so many times as far from it.</summary>
    private static Func<double, double> Lowered(double threshold, double ratio) => level => Math.Clamp((level - threshold) * (ratio - 1), -60, 0);

    /// <summary>
    /// Under the threshold only so much of the way to it is left: more and more louder, then less again, to nothing at -60 dB. It begins gently, over the knee.
    /// </summary>
    private static Func<double, double> Lifted(double threshold, double ratio, double knee) => level => (1 - ratio) * (
        level <= (threshold - 60) / 2 ? Math.Max(0, level + 60)
        : level <= threshold - (knee / 2) ? threshold - level
        : level < threshold + (knee / 2) ? Math.Pow(threshold + (knee / 2) - level, 2) / (2 * knee)
        : 0);

    private static double Ratio(double decibels) => Math.Pow(10, decibels / 20);

    private static double Decibels(double sample) => 20 * Math.Log10(Math.Max(sample, 1e-10));

    /// <summary>How fast something follows what it should be, up and down (ms).</summary>
    private sealed class Pace(double rate, double upwards, double downwards)
    {
        private readonly double up = Math.Exp(-1000 / (rate * upwards)), down = Math.Exp(-1000 / (rate * downwards));

        public double Go(double from, double to) => to + ((to > from ? up : down) * (from - to));
    }
}
