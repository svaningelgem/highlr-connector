using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Highlr;

/// <summary>The Highlr site the app is a window on.</summary>
public sealed record Site(Uri Address)
{
    /// <summary>One of its pages, by the path to it. ArgumentException when that leads elsewhere.</summary>
    public string At(string path) =>
        new Uri(Address, path).AbsoluteUri is var page && Owns(page) ? page : throw new ArgumentException($"{path} isn't one of the site's pages");

    /// <summary>Its Go live tab.</summary>
    public string Live => new Uri(Address, "/live").AbsoluteUri;

    /// <summary>Whether an address is one of its pages.</summary>
    public bool Owns(string address) => Uri.TryCreate(address, UriKind.Absolute, out var page) && (page.Scheme, page.Authority) == (Address.Scheme, Address.Authority);

    /// <summary>
    /// Whether an address opens in the app's window as it is: the site's pages, but for the way to a platform's login
    /// (<see cref="Connect"/>). The login itself, which Google refuses to show in an app, and every other site open in the player's
    /// own browser, where its address bar shows.
    /// </summary>
    public bool Shows(string address) => Owns(address) && !new Uri(address).AbsolutePath.StartsWith("/oauth/", StringComparison.Ordinal);

    /// <summary>The way to a platform's login, one of the site's addresses, for the browser to come back from it to that port of this PC (<see cref="WayBack"/>).</summary>
    public string Connect(string address, int port) => new Uri(Address, $"{address}{(address.Contains('?') ? '&' : '?')}app={port}").AbsoluteUri;

    /// <summary>Where the app's account takes a login that came back, by its word.</summary>
    public string Finish(string word) => new Uri(Address, $"/connect/finish?state={Uri.EscapeDataString(word)}").AbsoluteUri;

    /// <summary>
    /// Tells the site that an account's stream, by its key, is another game's from now on: the lives' titles, their pictures
    /// and the clips go by it. HttpRequestException, or OperationCanceledException, when it couldn't be told.
    /// </summary>
    public async Task PlaysAsync(HttpClient http, string key, string game)
    {
        using var said = new HttpRequestMessage(HttpMethod.Post, new Uri(Address, "/start")) { Content = new FormUrlEncodedContent([new("game", game)]) };
        said.Headers.Add("X-Highlr-Key", key);
        using var heard = await http.SendAsync(said);
        heard.EnsureSuccessStatusCode();
    }

    /// <summary>Whether a stream may go to a server: the site's own, encrypted. Not with a name before an @: OBS takes that for the server.</summary>
    public bool Takes(string server) =>
        Uri.TryCreate(server, UriKind.Absolute, out var there) && (there.Scheme, there.Host, there.UserInfo) == ("rtmps", Address.Host, "");
}

/// <summary>What a page asks for, by the name it does that with (<see cref="MainWindow"/>), and with a number when it wants an answer.</summary>
internal sealed record Asked(string Type, long? Id = null);

/// <summary>A stream that's asked for: where to, how it's made, and whether the app makes way for the game.</summary>
internal sealed partial record Start(string Server, string Key, Setup Setup, bool Away = false)
{
    /// <summary>Whether it goes to the site, with a stream key.</summary>
    public bool IsFor(Site site) => site.Takes(Server) && StreamKey().IsMatch(Key);

    [GeneratedRegex(@"^[0-9a-f]{32}\z")]
    private static partial Regex StreamKey();
}

/// <summary>Another way to make the stream that's on.</summary>
internal sealed record Change(Setup Setup);

/// <summary>What the page has the app keep for the next time.</summary>
internal sealed record Keep(JsonObject Settings);

/// <summary>A shortcut to the app in one of its <see cref="Shortcut.Places"/>: to be there, or gone from there.</summary>
internal sealed record PutShortcut(string Place, bool There);

/// <summary>The keys to listen to from now on, by the page's names for them.</summary>
internal sealed record HearKeys(Dictionary<string, Key> Keys);

/// <summary>One of them was pressed.</summary>
internal sealed record KeyPressed(string Name)
{
    public string Type => "key";
}

/// <summary>A sound for the player: a WAV file, in base 64.</summary>
internal sealed record Play(string Sound);

/// <summary>A microphone to listen to, as it would be on a stream.</summary>
internal sealed record Listen(Source Source);

/// <summary>What became of what a page asked with a number: "" when it was done, else why not.</summary>
internal sealed record Answer(long Id, string Error)
{
    public string Type => "answer";
}

/// <summary>
/// What the page hears each second: the app and what it can do, OBS, what's on this PC, where there's a shortcut to the app, which keys are listened to, what's
/// kept here for the page, the stream and how that's made, what went wrong.
/// </summary>
internal sealed record State(
    string Version, IReadOnlyCollection<string> Can, ObsState Obs, Pc Pc, IReadOnlyList<GameState> Games, string Front, IReadOnlyList<ProgramState> Programs, bool Voices,
    IReadOnlyDictionary<string, bool> Shortcuts, IReadOnlyList<string> Keys, JsonObject Kept, Live? Live, Setup? Setup, string Error)
{
    public string Type => "state";
}

/// <summary>
/// How loud everything was a moment ago, by its name (dB: 0 is as loud as can be, -100 nothing at all): on the stream, 20 times a second while there's one, or
/// of a microphone as it would be there, while the page asks for that.
/// </summary>
internal sealed record Level(IReadOnlyDictionary<string, double> Db)
{
    public string Type => "level";

    /// <summary>The levels by the loudest samples, 1 being as loud as can be.</summary>
    public static Level Of(IReadOnlyDictionary<string, double> loudest) =>
        new(loudest.ToDictionary(one => one.Key, one => Math.Round(20 * Math.Log10(one.Value > 1e-5 ? one.Value : 1e-5), 1)));
}

/// <summary>OBS: there, or how far its download is, or why it isn't.</summary>
internal sealed record ObsState(bool Ready, double Percent, string Error);

/// <summary>This PC: its Windows, its graphics cards as Windows numbers them, its screens, its microphones.</summary>
internal sealed record Pc(string Windows, IReadOnlyList<string> Cards, IReadOnlyList<ScreenState> Screens, IReadOnlyList<Microphone> Microphones);

/// <summary>A screen, in pixels, and whether it's the one Windows starts on.</summary>
internal sealed record ScreenState(int Width, int Height, bool Main);

/// <summary>A game to offer: whether it runs, and whether everybody's list has it.</summary>
internal sealed record GameState(string Name, bool Running, bool Known);

/// <summary>A program that can be heard on a stream too: whether it's there for that. It takes a window, once.</summary>
internal sealed record ProgramState(string Name, bool There);
