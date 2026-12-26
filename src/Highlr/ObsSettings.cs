using System.Text.Json;

namespace Highlr;

/// <summary>
/// What to stream and where to: the server and stream key, the microphone and how much louder it goes, how much quieter the game does (dB), the
/// picture's quality (kbit/s), whether the voice is evened out (<see cref="Evener"/>). All but where it goes can change during the stream.
/// </summary>
public sealed record Cast(
    string Server, string Key, Game Game, Microphone Microphone, double Gain, double Quieter = 0, int Quality = Cast.Best, bool Muted = false, bool Even = false)
{
    /// <summary>What YouTube asks for 1080p at 60.</summary>
    public const int Best = 12000;
}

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
/// OBS's own files, written before each start: one profile (1080p at 60, the server), one scene (the game's window and
/// sound, and the microphone: nothing else of this PC), the app's script. In its folder: it runs as a portable one.
/// </summary>
public static class ObsSettings
{
    /// <summary>The profile's, the scene's and its collection's name.</summary>
    public const string Name = "Highlr";

    private const int ByProgram = 2; // how OBS matches a window: by its program
    private const int Width = 1920, Height = 1080;

    /// <summary>Writes them into OBS's folder, with the pipe the script talks over.</summary>
    public static void Write(string obs, Cast cast, Encoder encoder, string pipe)
    {
        var config = Path.Combine(obs, "config", "obs-studio");
        var profile = Directory.CreateDirectory(Path.Combine(config, "basic", "profiles", Name)).FullName;
        var scenes = Directory.CreateDirectory(Path.Combine(config, "basic", "scenes")).FullName;
        var script = Path.Combine(config, "highlr.lua");
        WriteIni(Path.Combine(profile, "basic.ini"), new()
        {
            ["General"] = new() { ["Name"] = Name },
            ["Output"] = new() { ["Mode"] = "Advanced", ["DynamicBitrate"] = "true", ["Reconnect"] = "true", ["RetryDelay"] = "3", ["MaxRetries"] = "25" },
            ["AdvOut"] = new() { ["Encoder"] = encoder.Id, ["TrackIndex"] = "1", ["Track1Bitrate"] = "160" },
            ["Video"] = new()
            {
                ["BaseCX"] = $"{Width}", ["BaseCY"] = $"{Height}", ["OutputCX"] = $"{Width}", ["OutputCY"] = $"{Height}", ["FPSType"] = "0", ["FPSCommon"] = "60",
            },
            ["Audio"] = new() { ["SampleRate"] = "48000", ["ChannelSetup"] = "Stereo" },
        });
        WriteJson(Path.Combine(profile, "streamEncoder.json"), new Dictionary<string, object>(encoder.Settings) { ["bitrate"] = cast.Quality });
        WriteJson(Path.Combine(profile, "service.json"), new { type = "rtmp_custom", settings = new { server = cast.Server, key = cast.Key, use_auth = false } });
        using (var ours = typeof(ObsSettings).Assembly.GetManifestResourceStream("highlr.lua")!)
        using (var file = File.Create(script))
        {
            ours.CopyTo(file);
        }

        WriteJson(Path.Combine(scenes, $"{Name}.json"), Collection(cast, script.Replace('\\', '/'), pipe));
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

    private static object Collection(Cast cast, string script, string pipe)
    {
        // the names are the script's too; no window while an installed game isn't there yet: the script gets it
        const string picture = "Game", sound = "Game sound", microphone = "Mic", gain = "Gain";
        var window = cast.Game.Exe.Length > 0 ? new Window(0, 0, cast.Game.Exe, cast.Game.WindowClass, cast.Game.Name, 0).ForObs : "";
        object[] parts =
        [
            Source(2, "game_capture", picture, new()
            {
                ["window"] = window, ["priority"] = ByProgram, ["capture_mode"] = "window", ["capture_cursor"] = cast.Game.Cursor, ["capture_overlays"] = false,
            }),
            Source(3, "wasapi_process_output_capture", sound, new() { ["window"] = window, ["priority"] = ByProgram }, Gain(5, -cast.Quieter)),
            Source(
                4, "wasapi_input_capture", microphone, new() { ["device_id"] = cast.Microphone.Id },
                [
                    Gain(6, cast.Gain),
                    .. (cast.Even ? Evener.Filters : []).Select((filter, n) => Source(8 + n, filter.Kind, filter.Name, filter.Settings)),
                    Source(7, "limiter_filter", "Limiter", new() { ["threshold"] = Level.Most }), // a voice that's too loud is held back, not cut off
                ]),
        ];
        object Gain(int number, double db) => Source(number, "gain_filter", gain, new() { ["db"] = db });
        var items = new[] { (2, picture), (3, sound), (4, microphone) }.Select(part => new
        {
            id = part.Item1, name = part.Item2, source_uuid = Uuid(part.Item1), visible = true, align = 5, bounds_type = 2, bounds_align = 0,
            bounds = new { x = Width, y = Height }, pos = new { x = 0, y = 0 }, scale = new { x = 1, y = 1 }, scale_filter = "lanczos",
        });
        return new
        {
            name = Name, current_scene = Name, current_program_scene = Name, scene_order = new[] { new { name = Name } },
            sources = parts.Prepend(Source(1, "scene", Name, new() { ["id_counter"] = 4, ["items"] = items })),
            modules = new Dictionary<string, object> { ["scripts-tool"] = new[] { new { path = script, settings = new { pipe } } } },
            resolution = new { x = Width, y = Height }, current_transition = "Fade", transition_duration = 300, version = 2,
        };
    }

    private static object Source(int number, string kind, string name, Dictionary<string, object> settings, params object[] filters) =>
        new { id = kind, versioned_id = kind, name, uuid = Uuid(number), settings, filters };

    private static string Uuid(int number) => $"6f1a2b3c-0000-4000-8000-{number:D12}";

    private static void WriteIni(string path, Dictionary<string, Dictionary<string, string>> sections) =>
        File.WriteAllLines(path, sections.SelectMany(section => section.Value.Select(entry => $"{entry.Key}={entry.Value}").Prepend($"[{section.Key}]").Append("")));

    private static void WriteJson(string path, object content) => File.WriteAllText(path, JsonSerializer.Serialize(content));
}
