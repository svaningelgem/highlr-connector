using Xunit;

namespace Highlr.Tests;

public sealed class ClosingTests
{
    private static readonly Game One = new("One", "one.exe"), Two = new("Two", "two.exe");
    private readonly Closing closing = new();
    private double patience = 120;

    /// <summary>A look at that second of the stream, with these programs' windows: the seconds it still waits.</summary>
    private double? Look(double second, Game now, params string[] programs) =>
        closing.Look(now, [.. programs.Select((exe, at) => new Window(at, at, exe, "Any", "A window", 1))], TimeSpan.FromSeconds(second), patience)?.TotalSeconds;

    [Fact]
    public void AClosedGameIsWaitedForAsLongAsThePageSays()
    {
        Assert.Null(Look(0, One, "two.exe")); // it's still starting
        Assert.Null(Look(300, One, "two.exe"));
        Assert.Null(Look(301, One, "one.exe", "two.exe"));
        Assert.Equal(120, Look(400, One, "two.exe"));
        Assert.Equal(30, Look(490, One));
        Assert.Equal(0, Look(520, One));
        Assert.Equal(0, Look(521, One));
        patience = 0; // never stopped for that
        Assert.Null(Look(522, One));
        patience = 300;
        Assert.Equal(177, Look(523, One));
    }

    [Fact]
    public void ItsReturnOrAnotherGameEndsTheWait()
    {
        Look(0, One, "one.exe");
        Assert.Equal(60, new[] { Look(10, One), Look(70, One) }[1]);
        Assert.Null(Look(71, One, "one.exe")); // it had crashed
        Assert.Equal(120, Look(80, One));
        Assert.Null(Look(100, Two)); // gone over to, by hand: still starting
        Assert.Null(Look(101, Two, "two.exe"));
        Assert.Equal(120, Look(102, Two));
    }

    [Fact]
    public void KeptOnItWaitsForNothingUntilTheGameIsClosedAgain()
    {
        Look(0, One, "one.exe");
        Look(10, One);
        closing.Keep();
        Assert.Null(Look(500, One));
        Assert.Null(Look(600, One, "one.exe"));
        Assert.Equal(120, Look(700, One));
    }
}
