using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Highlr;

/// <summary>
/// A game on this PC: its name, as Twitch lists it; its program, by its own name (and its window's class) or by the folder
/// it's installed in; and what starts it, "" when only the player can.
/// </summary>
public sealed record Game(string Name, string Exe = "", string WindowClass = "", string Folder = "", string Start = "", bool Cursor = true)
{
    /// <summary>Whether a window is this game's.</summary>
    public bool Owns(Window window) => Exe.Length > 0
        ? window.Exe.Equals(Exe, StringComparison.OrdinalIgnoreCase) && (WindowClass.Length == 0 || window.Class == WindowClass)
        : window.Program.StartsWith(Folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>Its window, the biggest where it has more (a launcher's), if it runs.</summary>
    public Window? In(IEnumerable<Window> windows) => windows.Where(Owns).MaxBy(window => window.Area);
}

/// <summary>
/// The games on this PC: those known here, and what Steam and Epic installed, by their own lists. Any Windows user may write there: what can't be right is left out.
/// </summary>
public sealed partial class Library(string? steam, string epic)
{
    /// <summary>Always there. Fortnite draws its own cursor; Minecraft is whichever Java program has its window.</summary>
    public static readonly Game[] Known =
    [
        new("Fortnite", "FortniteClient-Win64-Shipping.exe", "UnrealWindow", Start: "com.epicgames.launcher://apps/Fortnite?action=launch&silent=true", Cursor: false),
        new("Minecraft", "javaw.exe", "GLFW30"),
    ];

    /// <summary>This PC's.</summary>
    public static Library Here => new(
        Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests"));

    /// <summary>
    /// The game a window in use shows someone playing: one known here by its window, another only full screen. Steam and Epic
    /// give a game's folder, so its launcher would do too, or a tool Steam lists among its games.
    /// </summary>
    public static Game? Played(IEnumerable<Game> games, Window window) => games.FirstOrDefault(game => game.Owns(window) && (window.Full || Known.Contains(game)));

    /// <summary>Every game, those known first, the others by name.</summary>
    public List<Game> Games() =>
        [.. Known, .. Steam().Concat(Epic()).Where(game => Known.All(known => known.Name != game.Name)).DistinctBy(game => game.Name).OrderBy(game => game.Name)];

    private IEnumerable<Game> Steam()
    {
        var libraries = steam is null ? "" : Read(Path.Combine(steam, "steamapps", "libraryfolders.vdf"));
        foreach (var library in Entry().Matches(libraries).Where(entry => entry.Groups[1].Value == "path"))
        {
            var apps = Path.Combine(library.Groups[2].Value.Replace(@"\\", @"\"), "steamapps");
            foreach (var manifest in Directory.Exists(apps) ? Directory.EnumerateFiles(apps, "appmanifest_*.acf") : [])
            {
                var app = Entry().Matches(Read(manifest)).DistinctBy(entry => entry.Groups[1].Value).ToDictionary(entry => entry.Groups[1].Value, entry => entry.Groups[2].Value);
                if (app.TryGetValue("appid", out var id) && app.TryGetValue("name", out var name) && app.TryGetValue("installdir", out var folder) && !Tool().IsMatch(name)
                    && !Path.IsPathRooted(folder) && !folder.Contains("..", StringComparison.Ordinal))
                {
                    yield return new Game(name, Folder: Path.Combine(apps, "common", folder), Start: $"steam://rungameid/{id}");
                }
            }
        }
    }

    private IEnumerable<Game> Epic() =>
        from manifest in Directory.Exists(epic) ? Directory.EnumerateFiles(epic, "*.item") : []
        let app = EpicApp.In(Read(manifest))
        where app.AppCategories.Contains("games") && app.DisplayName.Length > 0
        where Path.IsPathFullyQualified(app.InstallLocation) && !app.InstallLocation.AsSpan().ContainsAny(Path.GetInvalidPathChars())
        select new Game(app.DisplayName, Folder: Path.GetFullPath(app.InstallLocation), Start: $"com.epicgames.launcher://apps/{app.AppName}?action=launch&silent=true");

    /// <summary>A list's text; "" when it isn't there, or its launcher is writing it.</summary>
    private static string Read(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    /// <summary>What Epic keeps of a program it installed.</summary>
    private sealed record EpicApp(string DisplayName = "", string AppName = "", string InstallLocation = "")
    {
        public string[] AppCategories { get; init; } = [];

        /// <summary>The one in a manifest; an empty one when it's half written.</summary>
        public static EpicApp In(string manifest)
        {
            try
            {
                return JsonSerializer.Deserialize<EpicApp>(manifest, MainWindow.Json) ?? new EpicApp(); // no null where there can't be one
            }
            catch (JsonException)
            {
                return new EpicApp();
            }
        }
    }

    /// <summary>A name and its value in Steam's lists.</summary>
    [GeneratedRegex("""
        "([^"]+)"\s+"([^"]*)"
        """)]
    private static partial Regex Entry();

    /// <summary>What Steam installs that's no game.</summary>
    [GeneratedRegex("^(Steamworks |Proton|Steam Linux Runtime|SteamVR|(Wallpaper Engine|OBS Studio|VTube Studio|Soundpad|Lossless Scaling)$)")]
    private static partial Regex Tool();
}

/// <summary>
/// Where the player talks with others: Minecraft's voice chat (the mod Simple Voice Chat), whose voices play in the game's own sound, so they'd be on the
/// stream; and Discord, which is only when the player wants that.
/// </summary>
public static class VoiceChat
{
    /// <summary>Whether a window is Discord's, its test versions' too.</summary>
    public static bool IsDiscord(Window window) => window.Exe.ToLowerInvariant() is "discord.exe" or "discordptb.exe" or "discordcanary.exe";

    /// <summary>
    /// Whether Minecraft's is on where that was last played (its own launcher's folder or a Prism instance): unless its settings
    /// say disabled. On too while the game writes what's read here.
    /// </summary>
    public static bool On(string roaming)
    {
        try
        {
            return OnIn(roaming);
        }
        catch (IOException)
        {
            return true;
        }
    }

    private static bool OnIn(string roaming)
    {
        var prism = Path.Combine(roaming, "PrismLauncher", "instances");
        var instances = Directory.Exists(prism) ? Directory.EnumerateDirectories(prism).SelectMany(instance => Directory.EnumerateDirectories(instance, "*minecraft")) : [];
        var last = instances.Append(Path.Combine(roaming, ".minecraft"))
            .Where(folder => File.Exists(Log(folder))).MaxBy(folder => File.GetLastWriteTimeUtc(Log(folder)));
        if (last is null || !Directory.Exists(Path.Combine(last, "mods")) || !Directory.EnumerateFiles(Path.Combine(last, "mods"), "voicechat*.jar").Any())
        {
            return false;
        }

        var settings = Path.Combine(last, "config", "voicechat", "voicechat-client.properties");
        return !File.Exists(settings) || !File.ReadLines(settings).Contains("disabled=true");
    }

    private static string Log(string folder) => Path.Combine(folder, "logs", "latest.log");
}
