using System.Runtime.InteropServices;
using Xunit;

namespace Highlr.Tests;

/// <summary>The newest Highlr.exe is the one in the app's folder, under that name. Here other files play one: only their file version counts.</summary>
public sealed class InstalledTests : IDisposable
{
    private static readonly string Older = typeof(Installed).Assembly.Location; // 0.1.0
    private static readonly string Newer = typeof(FactAttribute).Assembly.Location; // of xunit, 4 or later

    private readonly Scratch scratch = new();
    private readonly Installed installed;
    private readonly string exe, menu;

    public InstalledTests()
    {
        (exe, menu) = (scratch.At("Highlr/Highlr.exe"), Directory.CreateDirectory(scratch.At("Start Menu")).FullName);
        installed = new Installed(Path.GetDirectoryName(exe)!, menu);
    }

    public void Dispose() => scratch.Dispose();

    [Fact]
    public void ADownloadIsCopied()
    {
        var download = scratch.At("Highlr (1).exe");
        File.Copy(Older, download);
        File.WriteAllText($"{download}:Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n"); // what a browser notes: Windows warns about such a file
        Assert.True(installed.IsOlderThan(download));
        installed.Take(download);
        Assert.False(installed.IsOlderThan(download));
        Assert.Equal(File.ReadAllBytes(download), File.ReadAllBytes(exe));
        Assert.True(File.Exists($"{download}:Zone.Identifier"));
        Assert.False(File.Exists($"{exe}:Zone.Identifier"));
        Assert.Equal([exe], Directory.GetFiles(Path.GetDirectoryName(exe)!));
    }

    [Fact]
    public void OnlyANewerOneTakesItsPlace()
    {
        installed.Take(Older);
        Assert.True(installed.IsOlderThan(Newer));
        installed.Take(Newer);
        Assert.False(installed.IsOlderThan(Older));
        Assert.Equal(File.ReadAllBytes(Newer), File.ReadAllBytes(exe));
    }

    [Fact]
    public void WhileItRunsNoneTakesItsPlace()
    {
        installed.Take(Older);
        var runs = NativeLibrary.Load(exe); // Windows keeps a program that runs in the same way
        try
        {
            Assert.False(installed.RunsInsteadOf(Newer, []));
            Assert.Equal(File.ReadAllBytes(Older), File.ReadAllBytes(exe));
            Assert.Equal([exe], Directory.GetFiles(Path.GetDirectoryName(exe)!));
        }
        finally
        {
            NativeLibrary.Free(runs);
        }
    }

    [Fact]
    public void ItNeverStartsItself()
    {
        installed.Take(Older);
        Assert.False(installed.RunsInsteadOf(exe.ToUpperInvariant(), []));
        Assert.False(installed.RunsInsteadOf(Newer, ["--site", "https://example.com", Installed.Mark])); // even if it's called something else there
        Assert.Equal(File.ReadAllBytes(Older), File.ReadAllBytes(exe));
        Assert.Empty(Directory.GetFiles(menu));
    }

    [Fact]
    public void ItsInTheStartMenu()
    {
        installed.AddToMenu();
        installed.AddToMenu();
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        Assert.Equal(exe, (string)shell.CreateShortcut(Path.Combine(menu, "Highlr.lnk")).TargetPath);
    }
}
