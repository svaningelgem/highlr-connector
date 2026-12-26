using System.Text.Json;
using System.Text.Json.Nodes;

namespace Highlr;

/// <summary>What the page keeps on this PC, for the next time: the microphone used here, how loud it goes, whatever it needs. The app only holds on to it.</summary>
internal static class Kept
{
    private const string Name = "settings.json";
    private const int Most = 1 << 16;

    /// <summary>What's kept in the app's folder; nothing when it can't be read.</summary>
    public static JsonObject Load(string home)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(Path.Combine(home, Name))) as JsonObject ?? [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    /// <summary>Keeps it there, instead of what was. ArgumentException when it's more than settings.</summary>
    public static void Save(string home, JsonObject settings)
    {
        var all = settings.ToJsonString();
        if (all.Length > Most)
        {
            throw new ArgumentException("that's too much to keep");
        }

        Directory.CreateDirectory(home);
        File.WriteAllText(Path.Combine(home, Name), all);
    }
}
