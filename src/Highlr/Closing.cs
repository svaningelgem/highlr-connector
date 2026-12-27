namespace Highlr;

/// <summary>Sees the streamed game closed: how long the stream waits for it to come back, after a crash say, before it stops by itself.</summary>
public sealed class Closing
{
    /// <summary>The game that was there last.</summary>
    public Game? Shown { get; set; }

    /// <summary>When it was closed, in the stream.</summary>
    public TimeSpan? Since { get; set; }

    /// <summary>Whether the stream goes on without it (<see cref="Keep"/>).</summary>
    public bool Kept { get; set; }

    /// <summary>
    /// One look at the windows there are, at a time in the stream: how long it still waits, of so many seconds (0: it doesn't stop for that); null while the
    /// game is there, or hasn't been yet.
    /// </summary>
    public TimeSpan? Look(Game now, IReadOnlyCollection<Window> windows, TimeSpan at, double seconds)
    {
        var patience = TimeSpan.FromSeconds(seconds);
        if (now.In(windows) is not null)
        {
            (Shown, Since, Kept) = (now, null, false);
        }
        else if (Shown != now)
        {
            Since = null; // another one, that's still starting
        }
        else
        {
            Since ??= at;
        }

        return Since is not { } gone || Kept || seconds == 0 ? null : at - gone < patience ? patience - (at - gone) : TimeSpan.Zero;
    }

    /// <summary>The stream goes on without the game, until that's closed again.</summary>
    public void Keep() => Kept = true;
}
