using Xunit;

namespace Highlr.Tests;

public sealed class ShortcutTests : IDisposable
{
    private readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    [Fact]
    public void ItLeadsToTheAppUntilItsTakenAway()
    {
        var shortcut = new Shortcut(scratch.Folder);
        shortcut.Remove(); // none there: nothing to take away
        Assert.False(shortcut.IsThere);
        shortcut.LeadTo(scratch.Write("ОБС ☺/Highlr (1).exe"));
        shortcut.LeadTo(scratch.Write("ОБС ☺/Highlr.exe"));
        Assert.True(shortcut.IsThere);
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        Assert.Equal(scratch.At("ОБС ☺/Highlr.exe"), (string)shell.NameSpace(scratch.Folder).ParseName("Highlr.lnk").GetLink.Path);
        shortcut.Remove();
        Assert.False(shortcut.IsThere);
    }

    [Fact]
    public void APageSaysWhereAndWhether()
    {
        Assert.Equal(new PutShortcut("desktop", true), PageSays.Read<PutShortcut>("""{"type": "shortcut", "id": 1, "place": "desktop", "there": true}"""));
        Assert.Equal(["menu", "desktop"], Shortcut.Places.Keys);
    }
}
