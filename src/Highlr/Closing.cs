namespace Highlr;

/// <summary>Sees the streamed game closed: how long the stream waits for it to come back, after a crash say, before it stops by itself.</summary>
public sealed class Closing
{
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(2);

    private Game? shown;
    private TimeSpan? since;
    private bool kept;

    /// <summary>One look at the windows there are, at a time in the stream: how long it still waits; null while the game is there, or hasn't been yet.</summary>
    public TimeSpan? Look(Game now, IReadOnlyCollection<Window> windows, TimeSpan at)
    {
        if (now.In(windows) is not null)
        {
            (shown, since, kept) = (now, null, false);
        }
        else if (shown != now)
        {
            since = null; // another one, that's still starting
        }
        else
        {
            since ??= at;
        }

        return since is not { } gone || kept ? null : at - gone < Patience ? Patience - (at - gone) : TimeSpan.Zero;
    }

    /// <summary>The stream goes on without the game, until that's closed again.</summary>
    public void Keep() => kept = true;
}
