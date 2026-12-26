using Xunit;

namespace Highlr.Tests;

public sealed class FollowerTests
{
    private static readonly Game One = new("One", "one.exe"), Two = new("Two", "two.exe"), Three = new("Three", "three.exe");
    private readonly Follower follower = new(window => new[] { One, Two, Three }.FirstOrDefault(game => game.Owns(window)));
    private double seconds = 5;

    /// <summary>That many looks, with these programs' windows, the first one in front: each time the game to go over to, "" for none.</summary>
    private string[] Looks(int times, Game now, params string[] programs) =>
        [.. Enumerable.Range(0, times).Select(_ => follower.Look(now, Open(programs), seconds)?.Name ?? "")];

    private static Window[] Open(string[] programs) => [.. programs.Select((exe, at) => new Window(at, at, exe, "Any", "A window", 1, Front: at == 0))];

    [Fact]
    public void AnotherGameInFrontForAWhileIsGoneOverTo()
    {
        Assert.All(Looks(20, One, "one.exe", "two.exe"), name => Assert.Equal("", name));
        Assert.Equal(["", "", "", "", "", "", "", "", "", "Two"], Looks(10, One, "two.exe", "one.exe"));
        Assert.All(Looks(20, Two, "two.exe", "one.exe"), name => Assert.Equal("", name));
        Assert.Equal("One", Looks(10, Two, "one.exe", "two.exe")[^1]);
    }

    [Fact]
    public void AfterAsLongAsThePageSaysOrNever()
    {
        Looks(1, One, "one.exe");
        seconds = 1;
        Assert.Equal(["", "Two"], Looks(2, One, "two.exe"));
        seconds = 0;
        Assert.DoesNotContain("Two", Looks(20, One, "two.exe"));
    }

    [Fact]
    public void OneThatComesByIsNot()
    {
        Looks(1, One, "one.exe");
        Assert.DoesNotContain("Two", Looks(9, One, "two.exe"));
        Assert.DoesNotContain("Three", Looks(9, One, "three.exe"));
        Assert.DoesNotContain("Two", Looks(9, One, "two.exe"));
        Assert.DoesNotContain("Two", Looks(1, One, "browser.exe", "two.exe"));
        Assert.DoesNotContain("Two", Looks(9, One, "two.exe"));
        Assert.Equal(["Two"], Looks(1, One, "two.exe"));
    }

    [Fact]
    public void WhatWasInFrontWhileThePickedGameStartsIsNot()
    {
        Assert.DoesNotContain("Two", Looks(50, One, "two.exe"));
        Assert.DoesNotContain("Two", Looks(50, One, "browser.exe", "two.exe"));
        Looks(1, One, "one.exe", "two.exe");
        Assert.Equal("Two", Looks(10, One, "two.exe")[^1]); // the picked one closed again
    }
}
