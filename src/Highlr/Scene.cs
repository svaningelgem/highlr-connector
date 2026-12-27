using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Highlr;

/// <summary>
/// What a stream has seen of this PC: the game that's shown, its program and its window as OBS names it; and the window of each program that's heard, which
/// goes on without one, sitting next to the clock.
/// </summary>
internal sealed record Seen(Game? Shown, string Exe, string Window, Dictionary<string, string> Heard);

/// <summary>
/// The scene in OBS, by what the page asked for and what's on this PC: the script there (highlr.lua) makes it so.
///
/// The app decides here what may be on a stream at all: a game's window and its sound, a microphone, Discord's sound, a text, and the site's own pages.
/// Never the desktop, another window or program, or a file, whatever a page asks for: whoever gets into the site gets no further than that.
/// </summary>
internal sealed partial class Scene(Site site)
{
    private const int ByProgram = 2; // how OBS matches a window: by its program
    private const int Widest = 7680, Highest = 4320, Day = 86_400;

    /// <summary>The programs that may be heard, besides the game.</summary>
    public static readonly IReadOnlyDictionary<string, Func<Window, bool>> Programs = new Dictionary<string, Func<Window, bool>> { ["Discord"] = VoiceChat.IsDiscord };

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] Kinds = ["game", "game sound", "microphone", "program", "text", "page"];

    // OBS's own, all but those that open a file or a program (mask_filter, clut_filter, vst_filter)
    private static readonly HashSet<string> Filters =
    [
        "gain_filter", "basic_eq_filter", "noise_suppress_filter", "nvidia_audiofx_filter", "noise_gate_filter", "expander_filter", "upward_compressor_filter",
        "compressor_filter", "limiter_filter", "invert_polarity_filter",
        "crop_filter", "scale_filter", "scroll_filter", "color_filter", "sharpness_filter", "hdr_tonemap_filter", "sdr_on_hdr_filter", "gpu_delay",
        "async_delay_filter", "color_key_filter", "chroma_key_filter", "luma_key_filter", "nv_greenscreen_filter", "nv_blur_filter", "nv_background_blur_filter",
    ];

    /// <summary>What it goes by, besides the windows there are.</summary>
    public Seen Seen { get; set; } = new(null, "", "", []);

    /// <summary>A setup that may be streamed, its microphone one that's here. ArgumentException, with the reason, when it may not.</summary>
    public static Setup Checked(Setup setup, Site site, IReadOnlyCollection<Microphone> microphones)
    {
        Distinct(setup.Sources.Select(source => source.Name));
        Must(setup.Sources.Count(source => source.Kind == "microphone") < 2, "a stream has one microphone"); // another may be all this PC plays
        var picture = setup.Picture;
        Must(
            picture is { Width: >= 320 and <= Widest, Height: >= 180 and <= Highest, Fps: >= 10 and <= 240, Kbps: >= 500 and <= 100_000 },
            $"no video is made like that: {picture}");
        Must(setup is { Follow: >= 0 and <= Day, Closing: >= 0 and <= Day }, "a stream waits a day for a game at most");
        foreach (var more in picture.Encoders.Values)
        {
            Plain(more);
            Must(more.All(setting => !setting.Key.EndsWith("opts", StringComparison.OrdinalIgnoreCase)), "an encoder's own words may name a file"); // x264opts
        }

        return setup with { Sources = [.. setup.Sources.Select(source => Checked(source, site, microphones))] };
    }

    /// <summary>The same for one source of it: a microphone that isn't here is Windows' own.</summary>
    public static Source Checked(Source source, Site site, IReadOnlyCollection<Microphone> microphones)
    {
        Must(Kinds.Contains(source.Kind), $"nothing of the kind \"{source.Kind}\" goes on a stream");
        Must(source.Kind != "program" || Programs.ContainsKey(source.Program), $"\"{source.Program}\" isn't a program to be heard on one");
        Must(source.Kind != "page" || site.At(source.Page).Length > 0, "a page is one of the site's");
        Must(source is { Volume: >= -100 and <= 30, Delay: >= -1000 and <= 20_000 }, $"\"{source.Name}\" can't be that loud, or that late");
        Must(source.Place is null or { Width: > 0 and <= Widest, Height: > 0 and <= Highest }, $"\"{source.Name}\" can't be that big");
        Plain(source.Settings, source.Kind == "text" ? "text" : "");
        Distinct(source.Filters.Select(filter => filter.Name));
        foreach (var filter in source.Filters)
        {
            Must(Filters.Contains(filter.Kind), $"there's no filter \"{filter.Kind}\" for one");
            Plain(filter.Settings);
        }

        _ = Loudness.Through(source.Filters, 48000); // numbers where OBS has them
        return source with { Device = (microphones.FirstOrDefault(microphone => microphone.Id == source.Device) ?? Microphone.Default).Id };
    }

    /// <summary>Whether a program is heard once it's asked for: it has, or had, a window.</summary>
    public bool Hears(string program) => Seen.Heard.ContainsKey(program);

    /// <summary>The scene now, for a setup that was checked, with the windows there are: the game's as it opens, or its launcher makes way for it.</summary>
    public string Of(Setup setup, Game game, IReadOnlyCollection<Window> windows)
    {
        if (game.In(windows) is { } there && (game != Seen.Shown || !there.Exe.Equals(Seen.Exe, StringComparison.OrdinalIgnoreCase)))
        {
            Seen = Seen with { Shown = game, Exe = there.Exe, Window = there.ForObs };
        }
        else if (Seen.Shown is null && game.Exe.Length > 0)
        {
            Seen = Seen with { Window = new Window(0, 0, game.Exe, game.WindowClass, game.Name, 0).ForObs }; // it's still starting; an installed one's window isn't known before it's there
        }

        foreach (var (name, owns) in Programs)
        {
            if (windows.FirstOrDefault(owns) is { } its)
            {
                Seen.Heard.TryAdd(name, its.ForObs);
            }
        }

        var sources = setup.Sources.Select(source => For(source, setup.Picture, Seen.Shown ?? game)).OfType<Source>();
        return JsonSerializer.Serialize(new { sources }, Json);
    }

    /// <summary>A source as OBS knows it; null while there's nothing to hear yet.</summary>
    private Source? For(Source source, Picture picture, Game game)
    {
        var place = source.Place ?? new Place(0, 0, picture.Width, picture.Height);
        return source.Kind switch
        {
            "game" => Made(
                "game_capture",
                new() { ["window"] = Seen.Window, ["priority"] = ByProgram, ["capture_mode"] = "window" },
                new() { ["capture_cursor"] = game.Cursor, ["capture_overlays"] = false }),
            "game sound" => Made("wasapi_process_output_capture", new() { ["window"] = Seen.Window, ["priority"] = ByProgram }),
            "microphone" => Made("wasapi_input_capture", new() { ["device_id"] = source.Device }),
            "program" when Seen.Heard.TryGetValue(source.Program, out var it) => Made("wasapi_process_output_capture", new() { ["window"] = it, ["priority"] = ByProgram }),
            "text" => Made("text_gdiplus", new() { ["read_from_file"] = false }),
            "page" => Made(
                "browser_source", // a picture: it can't steer OBS
                new()
                {
                    ["is_local_file"] = false, ["url"] = site.At(source.Page), ["width"] = place.Width, ["height"] = place.Height, ["webpage_control_level"] = 0,
                }),
            _ => null,
        };

        Source Made(string kind, JsonObject its, JsonObject? otherwise = null) =>
            source with { Kind = kind, Settings = With(otherwise ?? [], source.Settings, its), Place = place };
    }

    /// <summary>Those settings together: a later one's in the place of an earlier one's.</summary>
    private static JsonObject With(params JsonObject[] parts) =>
        [.. parts.SelectMany(part => part).GroupBy(setting => setting.Key, setting => setting.Value).Select(same => KeyValuePair.Create(same.Key, same.Last()?.DeepClone()))];

    private static void Distinct(IEnumerable<string> names)
    {
        var all = names.ToList();
        Must(all.TrueForAll(name => Name().IsMatch(name)) && all.Distinct().Count() == all.Count, $"names are words, each of its own: {string.Join(", ", all)}");
    }

    /// <summary>Nothing in it that could be the way to a file.</summary>
    private static void Plain(JsonObject settings, string free = "")
    {
        foreach (var (name, value) in settings.Where(setting => setting.Key != free))
        {
            if (value is JsonObject inside)
            {
                Plain(inside);
            }
            else
            {
                var path = value?.GetValueKind() == JsonValueKind.String && value.GetValue<string>().AsSpan().ContainsAny('/', '\\', ':');
                Must(value is JsonValue && !path, $"\"{name}\" can't be {value?.ToJsonString()}");
            }
        }
    }

    private static void Must(bool so, string otherwise)
    {
        if (!so)
        {
            throw new ArgumentException(otherwise);
        }
    }

    [GeneratedRegex(@"^\w[\w ]{0,39}\z")]
    private static partial Regex Name();
}
