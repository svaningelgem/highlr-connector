using Xunit;

namespace Highlr.Tests;

public sealed class KeysTests
{
    [Theory]
    [InlineData(0x78, 0, true)] // F9
    [InlineData(0x87, 0, true)] // F24, of a mouse with more buttons say
    [InlineData(0x13, 0, true)] // Pause
    [InlineData(0x4D, 2, true)] // Ctrl+M
    [InlineData(0x4D, 1 + 4, true)] // Alt+Shift+M
    [InlineData(0x4D, 0, false)] // M
    [InlineData(0x4D, 4, false)] // Shift+M
    [InlineData(0x31, 0, false)] // 1, or & on another keyboard
    [InlineData(0x61, 0, false)] // 1 beside the arrows
    [InlineData(0x20, 0, false)] // the space bar
    [InlineData(0xBE, 0, false)] // a full stop
    public void WhatIsTypedIsNeverHeard(int code, int with, bool heard) => Assert.Equal(!heard, new Key(code, with).Types);

    [Fact]
    public void APageSaysWhichKeysAndHearsWhichWasPressed()
    {
        var asked = PageSays.Read<HearKeys>("""{"type": "keys", "id": 1, "keys": {"mute": {"code": 120, "with": 0}, "clip": {"code": 77, "with": 2}}}""").Keys;
        Assert.Equal((new Key(120), new Key(77, 2)), (asked["mute"], asked["clip"]));
        Assert.Equal("""{"name":"mute","type":"key"}""", System.Text.Json.JsonSerializer.Serialize(new KeyPressed("mute"), MainWindow.Json));
    }

    [Fact]
    public void AnotherProgramsKeyStaysTheirs()
    {
        var token = TestContext.Current.CancellationToken;
        using var taken = new ManualResetEventSlim();
        using var done = new ManualResetEventSlim();
        var other = new Thread(() =>
        {
            var (its, given) = (new Keys(), new Dictionary<string, Key> { ["theirs"] = new(0x87, 1 + 2 + 4) }); // Ctrl+Alt+Shift+F24
            its.Listen(given);
            its.Listen(given); // its own, once more
            taken.Set();
            done.Wait(token);
            its.Listen(new Dictionary<string, Key>());
        });
        other.Start();
        taken.Wait(token);
        var keys = new Keys();
        var why = Assert.Throws<ArgumentException>(() => keys.Listen(new Dictionary<string, Key> { ["mute"] = new(0x87, 7), ["m"] = new(0x4D), ["clip"] = new(0x86, 7) }));
        Assert.Equal(["clip"], keys.Names); // that one's free
        Assert.Contains("for typing", why.Message);
        Assert.Contains("Another program", Assert.Throws<ArgumentException>(() => keys.Listen(new Dictionary<string, Key> { ["mute"] = new(0x87, 7) })).Message);
        done.Set();
        other.Join();
        keys.Listen(new Dictionary<string, Key> { ["mute"] = new(0x87, 7) });
        Assert.Equal(["mute"], keys.Names);
        keys.Listen(new Dictionary<string, Key>());
        Assert.Empty(keys.Names);
    }
}
