using Xunit;

namespace Highlr.Tests;

public sealed class ShortcutTests : IDisposable
{
    private readonly Scratch scratch = new();
    private readonly dynamic windows = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
    private readonly string app, download;
    private readonly Shortcut desktop;

    public ShortcutTests()
    {
        (app, download) = (scratch.Write("Highlr/Highlr.exe"), scratch.Write("Downloads/Highlr.exe"));
        desktop = new Shortcut(Directory.CreateDirectory(scratch.At("Desktop")).FullName);
    }

    public void Dispose() => scratch.Dispose();

    [Fact]
    public void ItLeadsToTheAppUntilItsTakenAway()
    {
        desktop.Remove(); // none there: nothing to take away
        Assert.False(desktop.IsThere);
        var there = scratch.Write("ОБС ☺/Highlr.exe");
        desktop.LeadTo(app);
        desktop.LeadTo(there);
        Assert.True(desktop.IsThere);
        dynamic explorer = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        Assert.Equal(there, (string)explorer.NameSpace(scratch.At("Desktop")).ParseName("Highlr.lnk").GetLink.Path);
        desktop.Remove();
        Assert.False(desktop.IsThere);
        Assert.False(new Shortcut(scratch.At("none")).IsThere);
        Assert.False(new Shortcut("").IsThere); // Windows doesn't know such a folder
    }

    [Theory]
    [InlineData("Highlr", "Highlr.exe")]
    [InlineData("Highlr.exe - Snelkoppeling", "Highlr.exe")] // as Windows calls one
    [InlineData("highlr (1)", "highlr (1).exe")]
    public void OneToADownloadLeadsToTheAppOnceThatOpens(string name, string file)
    {
        var shortcut = Put(name, scratch.Write($"Downloads/{file}"), "--site https://example.com");
        File.Delete(scratch.At($"Downloads/{file}")); // cleaned up
        Assert.True(desktop.IsThere);
        desktop.Mend(app);
        Assert.Equal((app, "--site https://example.com", scratch.At("Highlr")), ((string)shortcut().TargetPath, (string)shortcut().Arguments, (string)shortcut().WorkingDirectory));
        Assert.Equal([$"{name}.lnk"], Directory.GetFiles(scratch.At("Desktop")).Select(Path.GetFileName));
        desktop.LeadTo(download); // no second one beside it
        Assert.Equal([$"{name}.lnk"], Directory.GetFiles(scratch.At("Desktop")).Select(Path.GetFileName));
        desktop.Remove();
        Assert.False(desktop.IsThere);
    }

    [Fact]
    public void OneThatsRightIsLeftAsItIs()
    {
        desktop.LeadTo(app);
        var before = new DateTime(2026, 12, 27);
        File.SetLastWriteTime(scratch.At("Desktop/Highlr.lnk"), before);
        desktop.Mend(app);
        desktop.LeadTo(app);
        Assert.Equal(before, File.GetLastWriteTime(scratch.At("Desktop/Highlr.lnk")));
    }

    [Fact]
    public void ThePlayersOtherShortcutsAreTheirs()
    {
        var clips = Put("Highlr clips", scratch.At("Downloads"));
        var site = Put("Highlr site", scratch.Write("Firefox/firefox.exe"), "https://highlr.com");
        scratch.Write("Desktop/highlr broken.lnk", "not a shortcut");
        Assert.False(desktop.IsThere);
        desktop.Mend(app);
        desktop.LeadTo(app);
        desktop.Remove();
        Assert.Equal((scratch.At("Downloads"), scratch.At("Firefox/firefox.exe")), ((string)clips().TargetPath, (string)site().TargetPath));
        Assert.Equal(3, Directory.GetFiles(scratch.At("Desktop")).Length);
    }

    [Fact]
    public void APageSaysWhereAndWhether()
    {
        Assert.Equal(new PutShortcut("desktop", true), PageSays.Read<PutShortcut>("""{"type": "shortcut", "id": 1, "place": "desktop", "there": true}"""));
        Assert.Equal(["menu", "desktop"], Shortcut.Places.Keys);
    }

    /// <summary>A shortcut the player made; what's given back reads it.</summary>
    private Func<dynamic> Put(string name, string target, string args = "")
    {
        dynamic Read() => windows.CreateShortcut(scratch.At($"Desktop/{name}.lnk"));
        var made = Read();
        (made.TargetPath, made.Arguments, made.WorkingDirectory) = (target, args, scratch.At("Downloads"));
        made.Save();
        return Read;
    }
}
