using System.Text.Json.Nodes;

namespace Highlr;

/// <summary>
/// A stream as the page wants it. The page knows how a stream is best set up, the app what's on this PC: so anything about one can change on the site alone.
/// </summary>
/// <param name="Game">One of this PC's games, by its name.</param>
/// <param name="Sources">What's on it, from the back to the front.</param>
/// <param name="Picture">How the video is made.</param>
/// <param name="Follow">So many seconds another game has to be played before the stream goes over to it; 0: it never does.</param>
/// <param name="Closing">So many seconds it goes on after its game was closed; 0: until it's stopped.</param>
public sealed record Setup(string Game, Source[] Sources, Picture Picture, double Follow = 0, double Closing = 0);

/// <summary>
/// The video: its size, its frames a second, its quality (kbit/s). Only the last can change during a stream. `Encoders` has more settings for what makes it,
/// by OBS's name for that: which one it is depends on the graphics card.
/// </summary>
public sealed record Picture(int Width, int Height, int Fps, int Kbps)
{
    public Dictionary<string, JsonObject> Encoders { get; init; } = [];
}

/// <summary>Something that's seen or heard on a stream: its name in OBS, and its kind, one of those <see cref="Scene"/> knows.</summary>
public sealed record Source(string Name, string Kind)
{
    /// <summary>A microphone's id.</summary>
    public string Device { get; init; } = "";

    /// <summary>The program that's heard.</summary>
    public string Program { get; init; } = "";

    /// <summary>The site's page that's shown.</summary>
    public string Page { get; init; } = "";

    /// <summary>More settings, as OBS has them for such a source.</summary>
    public JsonObject Settings { get; init; } = [];

    /// <summary>OBS's filters on it, in their order.</summary>
    public Filter[] Filters { get; init; } = [];

    public bool Muted { get; init; }

    /// <summary>How much louder it goes (dB), after its filters.</summary>
    public double Volume { get; init; }

    /// <summary>How much later its sound comes (ms); below 0, sooner.</summary>
    public double Delay { get; init; }

    /// <summary>Its sound in the middle, instead of on the side it comes in at.</summary>
    public bool Mono { get; init; }

    /// <summary>Where it is on the picture: all over it, unless this says so.</summary>
    public Place? Place { get; init; }
}

/// <summary>A filter of OBS's: its name on the source, its kind, how it's set.</summary>
public sealed record Filter(string Name, string Kind)
{
    public JsonObject Settings { get; init; } = [];
}

/// <summary>A part of the picture, in pixels.</summary>
public sealed record Place(int X, int Y, int Width, int Height);
