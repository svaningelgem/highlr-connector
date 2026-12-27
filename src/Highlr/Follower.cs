namespace Highlr;

/// <summary>Sees the player go over to another game: in front of everything else for a while, once the one picked has shown.</summary>
/// <param name="played">The game a window in front shows someone playing, if the stream may go over to it (<see cref="Library.Played"/>).</param>
public sealed class Follower(Func<Window, Game?> played)
{
    private Game? other;
    private int looks;

    /// <summary>Whether the game that was picked has shown.</summary>
    public bool Shown { get; set; }

    /// <summary>
    /// One look at the windows there are, two a second, while the stream shows a game: the one to go over to, if any, after so many seconds (0: never).
    /// </summary>
    public Game? Look(Game now, IReadOnlyCollection<Window> windows, double seconds)
    {
        Shown |= now.In(windows) is not null; // while it starts, what's in front was there before
        var front = windows.FirstOrDefault(window => window.Front);
        var game = front is null || now.Owns(front) ? null : played(front);
        (other, looks) = (game, game is null ? 0 : game == other ? looks + 1 : 1);
        return Shown && seconds > 0 && looks >= seconds * 2 ? other : null;
    }
}
