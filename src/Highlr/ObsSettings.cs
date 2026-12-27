using System.Text.Json;
using System.Text.Json.Nodes;

namespace Highlr;

/// <summary>What makes the video, as OBS names it, and its settings.</summary>
public sealed record Encoder(string Id, Dictionary<string, object> Settings)
{
    /// <summary>The ones to try on a PC with these graphics cards: the best card's own, the processor last.</summary>
    public static IEnumerable<Encoder> For(IReadOnlyCollection<string> cards)
    {
        const string nvidia = "VEN_10DE", amd = "VEN_1002", intel = "VEN_8086";
        bool Has(string maker) => cards.Any(card => card.Contains(maker, StringComparison.OrdinalIgnoreCase));
        if (Has(nvidia))
        {
            yield return With("obs_nvenc_h264_tex", ("rate_control", "cbr"), ("preset", "p5"), ("tune", "hq"), ("multipass", "qres"));
        }

        if (Has(amd))
        {
            yield return With("h264_texture_amf", ("rate_control", "CBR"), ("preset", "quality"));
        }

        if (Has(intel))
        {
            yield return With("obs_qsv11_v2", ("rate_control", "CBR"), ("target_usage", "TU4"));
        }

        yield return With("obs_x264", ("rate_control", "CBR"), ("preset", "veryfast"));
    }

    // a keyframe every 2 s: YouTube and Twitch want them
    private static Encoder With(string id, params (string Name, object Value)[] more) =>
        new(id, new(more.Select(setting => KeyValuePair.Create(setting.Name, setting.Value))) { ["keyint_sec"] = 2, ["profile"] = "high" });
}

/// <summary>
/// OBS's own files, written before each start: one profile (the picture, the server) and an empty scene with the app's script, which fills it (<see cref="Scene"/>).
/// In its folder: it runs as a portable one.
/// </summary>
public static class ObsSettings
{
    /// <summary>The profile's, the scene's and its collection's name.</summary>
    public const string Name = "Highlr";

    private const string Service = "service.json";

    /// <summary>Leaves no stream key behind in OBS's folder, once it's done with it.</summary>
    public static void Forget(string obs)
    {
        try
        {
            if (Path.Combine(obs, "config", "obs-studio", "basic", "profiles", Name, Service) is var key && File.Exists(key))
            {
                File.Delete(key);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // OBS still has it: after the next stream then
        }
    }

    /// <summary>The app's script in OBS.</summary>
    public static Stream Script() => typeof(ObsSettings).Assembly.GetManifestResourceStream("highlr.lua")!;

    /// <summary>Writes them into OBS's folder, with the pipe the script talks over.</summary>
    public static void Write(string obs, Cast cast, Encoder encoder, string pipe)
    {
        var config = Path.Combine(obs, "config", "obs-studio");
        var profile = Directory.CreateDirectory(Path.Combine(config, "basic", "profiles", Name)).FullName;
        var scenes = Directory.CreateDirectory(Path.Combine(config, "basic", "scenes")).FullName;
        var script = Path.Combine(config, "highlr.lua");
        var picture = cast.Setup.Picture;
        var (width, height) = ($"{picture.Width}", $"{picture.Height}");
        WriteIni(Path.Combine(profile, "basic.ini"), new()
        {
            ["General"] = new() { ["Name"] = Name },
            ["Output"] = new() { ["Mode"] = "Advanced", ["DynamicBitrate"] = "true", ["Reconnect"] = "true", ["RetryDelay"] = "3", ["MaxRetries"] = "25" },
            ["AdvOut"] = new() { ["Encoder"] = encoder.Id, ["TrackIndex"] = "1", ["Track1Bitrate"] = "160" },
            ["Video"] = new() { ["BaseCX"] = width, ["BaseCY"] = height, ["OutputCX"] = width, ["OutputCY"] = height, ["FPSType"] = "1", ["FPSInt"] = $"{picture.Fps}" },
            ["Audio"] = new() { ["SampleRate"] = "48000", ["ChannelSetup"] = "Stereo" },
        });
        var settings = new Dictionary<string, object>(encoder.Settings) { ["bitrate"] = picture.Kbps };
        foreach (var (name, value) in picture.Encoders.GetValueOrDefault(encoder.Id, new JsonObject()))
        {
            settings[name] = value!;
        }

        WriteJson(Path.Combine(profile, "streamEncoder.json"), settings);
        WriteJson(Path.Combine(profile, Service), new { type = "rtmp_custom", settings = new { server = cast.Server, key = cast.Key, use_auth = false } });
        using (var ours = Script())
        using (var file = File.Create(script))
        {
            ours.CopyTo(file);
        }

        WriteJson(Path.Combine(scenes, $"{Name}.json"), new
        {
            name = Name, current_scene = Name, current_program_scene = Name, scene_order = new[] { new { name = Name } },
            sources = new[]
            {
                new
                {
                    id = "scene", versioned_id = "scene", name = Name, uuid = "6f1a2b3c-0000-4000-8000-000000000001",
                    settings = new { id_counter = 0, items = Array.Empty<object>() },
                },
            },
            modules = new Dictionary<string, object> { ["scripts-tool"] = new[] { new { path = script.Replace('\\', '/'), settings = new { pipe } } } },
            resolution = new { x = picture.Width, y = picture.Height }, current_transition = "Fade", transition_duration = 300, version = 2,
        });
        // FirstRun: there was one, so no wizard
        WriteIni(Path.Combine(config, "user.ini"), new()
        {
            ["General"] = new() { ["FirstRun"] = "true" },
            ["Basic"] = new() { ["Profile"] = Name, ["ProfileDir"] = Name, ["SceneCollection"] = Name, ["SceneCollectionFile"] = Name, ["ConfigOnNewProfile"] = "false" },
            ["BasicWindow"] = new() { ["SysTrayEnabled"] = "true", ["SysTrayWhenStarted"] = "true", ["SysTrayMinimizeToTray"] = "true" },
        });
        // it was ended without closing: OBS would ask about its safe mode first
        if (Directory.Exists(Path.Combine(config, ".sentinel")))
        {
            Directory.Delete(Path.Combine(config, ".sentinel"), true);
        }
    }

    private static void WriteIni(string path, Dictionary<string, Dictionary<string, string>> sections) =>
        File.WriteAllLines(path, sections.SelectMany(section => section.Value.Select(entry => $"{entry.Key}={entry.Value}").Prepend($"[{section.Key}]").Append("")));

    private static void WriteJson(string path, object content) => File.WriteAllText(path, JsonSerializer.Serialize(content));
}
