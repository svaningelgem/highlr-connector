using System.Text.Json;

namespace Highlr;

/// <summary>
/// What the app remembers: the microphone last used and how much louder it goes, whether the voice is evened out, how much quieter the game goes (dB), the
/// picture's quality (kbit/s), whether a stream follows the player to another game, and whether Discord is heard on it.
/// </summary>
public sealed record Settings(
    string Microphone = "", double Gain = 0, bool FollowGame = false, bool Discord = false, double Quieter = 0, int Quality = Cast.Best, bool Even = true)
{
    private const string Name = "settings.json";

    /// <summary>The ones kept in the app's folder, if they can be read.</summary>
    public static Settings Load(string home)
    {
        try
        {
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(home, Name))) ?? new Settings();
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return new Settings();
        }
    }

    /// <summary>Keeps them there.</summary>
    public void Save(string home)
    {
        Directory.CreateDirectory(home);
        File.WriteAllText(Path.Combine(home, Name), JsonSerializer.Serialize(this));
    }
}
