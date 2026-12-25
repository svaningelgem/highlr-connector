using Xunit;

namespace Highlr.Tests;

public sealed class GamesTests : IDisposable
{
    private readonly Scratch scratch = new();

    public void Dispose() => scratch.Dispose();

    private static Window Of(string program, string type = "Any", int area = 1000) => new(1, 2, program, type, "A window", area);

    /// <summary>Steam in one folder with a second library in another, and Epic's list.</summary>
    private Library Installed()
    {
        var other = scratch.At("other").Replace(@"\", @"\\");
        scratch.Write("steam/steamapps/libraryfolders.vdf", $$"""
            "libraryfolders"
            {
                "0" { "path"  "{{scratch.At("steam").Replace(@"\", @"\\")}}" "apps" { "10" "123" } }
                "1" { "path"  "{{other}}" "apps" { "20" "456" } }
                "2" { "path"  "Z:\\gone" }
            }
            """);
        void Steam(string library, int id, string name, string folder) => scratch.Write($"{library}/steamapps/appmanifest_{id}.acf", $$"""
            "AppState"
            {
                "appid"  "{{id}}"
                "name"  "{{name}}"
                "installdir"  "{{folder}}"
                "UserConfig" { "name" "something else" }
            }
            """);
        Steam("steam", 10, "Second Game", "Second");
        Steam("steam", 228980, "Steamworks Common Redistributables", "Steamworks Shared");
        Steam("other", 20, "First Game: Deluxe", "First");
        void Epic(string file, string name, string app, string kind) => scratch.Write($"epic/{file}.item",
            $$"""{"DisplayName": "{{name}}", "AppName": "{{app}}", "InstallLocation": "D:/Epic/{{app}}", "AppCategories": ["public", "{{kind}}"]}""");
        Epic("a", "Fortnite", "Fortnite", "games");
        Epic("b", "Third Game", "abc123", "games");
        Epic("c", "An Editor", "def456", "engines");
        scratch.Write("epic/d.item", "{\"DisplayName\": \"Half writ");
        return new Library(scratch.At("steam"), scratch.At("epic"));
    }

    [Fact]
    public void KnownGamesComeFirstThenWhatSteamAndEpicInstalled()
    {
        var games = Installed().Games();
        Assert.Equal(["Fortnite", "Minecraft", "First Game: Deluxe", "Second Game", "Third Game"], games.Select(game => game.Name));
        Assert.Equal("steam://rungameid/20", games[2].Start);
        Assert.Equal(scratch.At("other/steamapps/common/First"), games[2].Folder);
        Assert.Equal("com.epicgames.launcher://apps/abc123?action=launch&silent=true", games[4].Start);
    }

    [Fact]
    public void WithoutSteamOrEpicTheKnownGamesAreThere() =>
        Assert.Equal(Library.Known, new Library(null, scratch.At("none")).Games());

    [Fact]
    public void AGameIsFoundByItsOwnProgramAndWindow()
    {
        var minecraft = Library.Known.Single(game => game.Name == "Minecraft");
        Assert.True(minecraft.Owns(Of(@"C:\Java\bin\JAVAW.exe", "GLFW30")));
        Assert.False(minecraft.Owns(Of(@"C:\Java\bin\javaw.exe", "SunAwtFrame")));
        Assert.False(minecraft.Owns(Of(@"C:\Java\bin\java.exe", "GLFW30")));
    }

    [Fact]
    public void AnInstalledGameIsFoundByItsFolderAndItsBiggestWindow()
    {
        var game = new Game("One", Folder: @"D:\Games\One");
        var (launcher, itself) = (Of(@"D:\Games\One\Launcher.exe", area: 10), Of(@"d:\games\one\bin\one.exe", area: 1000));
        Assert.Equal(itself, game.In([Of(@"D:\Games\One More\more.exe", area: 5000), launcher, itself]));
        Assert.Null(game.In([Of(@"D:\Games\One More\more.exe"), Of("")]));
    }

    [Fact]
    public void AnInstalledGameIsPlayedOnceItIsFullScreen()
    {
        var (one, tool) = (new Game("One", Folder: @"D:\Games\One"), Of(@"C:\tool.exe") with { Full = true });
        Game[] games = [.. Library.Known, one];
        Assert.Null(Library.Played(games, Of(@"D:\Games\One\Launcher.exe")));
        Assert.Equal(one, Library.Played(games, Of(@"D:\Games\One\one.exe") with { Full = true }));
        Assert.Equal("Minecraft", Library.Played(games, Of(@"C:\Java\bin\javaw.exe", "GLFW30"))?.Name);
        Assert.Null(Library.Played(games, tool));
    }

    [Fact]
    public void SteamsToolsAreNoGames()
    {
        scratch.Write("steam/steamapps/libraryfolders.vdf", $$"""{ "0" { "path"  "{{scratch.At("steam").Replace(@"\", @"\\")}}" } }""");
        foreach (var (id, name) in new[] { (1, "Wallpaper Engine"), (2, "Proton 9.0"), (3, "Proton Runner"), (4, "Soundpad Wars") })
        {
            scratch.Write($"steam/steamapps/appmanifest_{id}.acf", $$"""{ "appid"  "{{id}}" "name"  "{{name}}" "installdir"  "{{id}}" }""");
        }

        Assert.Equal(["Soundpad Wars"], new Library(scratch.At("steam"), scratch.At("none")).Games().Skip(Library.Known.Length).Select(game => game.Name));
    }

    [Fact]
    public async Task AWindowOverTheWholeScreenIsFullScreenAndTheOneInUseInFront()
    {
        // a window needs a thread of its own kind
        var seen = new TaskCompletionSource<(bool Full, bool Smaller, bool Maximized, bool Used, bool Front)>();
        var desktop = new Thread(() =>
        {
            using var maximized = new Form { Text = $"maximized {Guid.NewGuid()}", WindowState = FormWindowState.Maximized };
            using var full = new Form { Text = $"full {Guid.NewGuid()}", FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual };
            Window Seen(Form form) => Desktop.Windows().Single(window => window.Title == form.Text);
            maximized.Show();
            full.Bounds = Screen.PrimaryScreen!.Bounds;
            full.Show();
            full.Activate();
            Application.DoEvents();
            var (whole, other, used) = (Seen(full), Seen(maximized), Desktop.Windows().Any(window => window.Front));
            full.Height -= 1;
            seen.SetResult((whole.Full, Seen(full).Full, other.Full, used, whole.Front && !other.Front));
        });
        desktop.SetApartmentState(ApartmentState.STA);
        desktop.Start();
        var (isFull, smaller, titled, inUse, inFront) = await seen.Task;
        Assert.Equal((true, false, false), (isFull, smaller, titled));
        Assert.SkipUnless(inUse, "nobody's at this desktop, so no window is in front");
        Assert.True(inFront);
    }

    [Fact]
    public void AWindowIsNamedAsObsNamesOne() =>
        Assert.Equal("Quest #22 9#3A the end:Any:quest.exe", (Of(@"C:\quest.exe") with { Title = "Quest # 9: the end" }).ForObs);

    [Theory]
    [InlineData("disabled=false", true)]
    [InlineData("disabled=true", false)]
    [InlineData(null, true)]
    public void VoiceChatIsOnUnlessItsSettingsSayDisabled(string? settings, bool on)
    {
        scratch.Write(".minecraft/logs/latest.log");
        scratch.Write(".minecraft/mods/voicechat-fabric-1.0.jar");
        if (settings is not null)
        {
            scratch.Write(".minecraft/config/voicechat/voicechat-client.properties", $"#settings\n{settings}\n");
        }

        Assert.Equal(on, VoiceChat.On(scratch.Folder));
    }

    [Theory]
    [InlineData(@"C:\Users\me\AppData\Local\Discord\app-1.0.9200\Discord.exe", true)]
    [InlineData(@"C:\Users\me\AppData\Local\DiscordCanary\app-1.0.500\DiscordCanary.exe", true)]
    [InlineData(@"C:\Discord\Update.exe", false)]
    [InlineData(@"C:\Program Files\Mozilla Firefox\firefox.exe", false)]
    public void DiscordIsKnownByItsProgram(string program, bool discord) =>
        Assert.Equal(discord, VoiceChat.IsDiscord(new Window(1, 2, program, "Chrome_WidgetWin_1", "Discord", 0)));

    [Fact]
    public void VoiceChatIsOnWhileItsSettingsAreWritten()
    {
        scratch.Write(".minecraft/logs/latest.log");
        scratch.Write(".minecraft/mods/voicechat-fabric-1.0.jar");
        var settings = scratch.Write(".minecraft/config/voicechat/voicechat-client.properties", "disabled=true\n");
        Assert.False(VoiceChat.On(scratch.Folder));
        using var writing = new FileStream(settings, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
        Assert.True(VoiceChat.On(scratch.Folder));
    }

    [Fact]
    public void VoiceChatCountsWhereMinecraftWasLastPlayed()
    {
        Assert.False(VoiceChat.On(scratch.Folder));
        var prism = scratch.Write("PrismLauncher/instances/One/minecraft/logs/latest.log");
        scratch.Write("PrismLauncher/instances/One/minecraft/mods/voicechat-1.0.jar");
        var own = scratch.Write(".minecraft/logs/latest.log");
        File.SetLastWriteTimeUtc(prism, DateTime.UtcNow.AddDays(-1));
        Assert.False(VoiceChat.On(scratch.Folder));
        File.SetLastWriteTimeUtc(own, DateTime.UtcNow.AddDays(-2));
        Assert.True(VoiceChat.On(scratch.Folder));
    }
}
