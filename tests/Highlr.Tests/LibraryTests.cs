using Xunit;

namespace Highlr.Tests;

/// <summary>The lists of Steam and Epic lie where any Windows user may write: one that's broken, or made up, is no reason not to open.</summary>
public sealed class LibraryTests : IDisposable
{
    private readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"DisplayName": "A game", "InstallLocation": null, "AppName": "a", "AppCategories": ["games"]}""")]
    [InlineData("""{"DisplayName": "A game", "InstallLocation": "C:\\a\u0000b", "AppName": "a", "AppCategories": ["games"]}""")]
    [InlineData("""{"DisplayName": "A game", "InstallLocation": "C:\\games\\a", "AppName": "a", "AppCategories": null}""")]
    public void ABrokenLineInEpicsListIsLeftOut(string line)
    {
        scratch.Write("epic/a.item", line);
        scratch.Write("epic/b.item", """{"DisplayName": "B", "InstallLocation": "C:\\games\\b", "AppName": "b", "AppCategories": ["public", "games"]}""");
        Assert.Equal([.. Library.Known.Select(game => game.Name), "B"], new Library(null, scratch.At("epic")).Games().Select(game => game.Name));
    }

    [Fact]
    public void AGameOfSteamsIsInSteamsFolder()
    {
        scratch.Write("steam/steamapps/libraryfolders.vdf", $"\"path\"\t\"{scratch.At("steam").Replace("\\", @"\\")}\"");
        foreach (var (id, folder) in new[] { ("1", "One"), ("2", @"C:\\Program Files\\A browser"), ("3", @"..\\..\\..\\Elsewhere") })
        {
            scratch.Write($"steam/steamapps/appmanifest_{id}.acf", $"\"appid\"\t\"{id}\"\n\"name\"\t\"Game {id}\"\n\"installdir\"\t\"{folder}\"");
        }

        Assert.Equal([.. Library.Known.Select(game => game.Name), "Game 1"], new Library(scratch.At("steam"), "").Games().Select(game => game.Name));
    }
}
