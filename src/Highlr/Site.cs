using System.Text.RegularExpressions;

namespace Highlr;

/// <summary>The Highlr site the app is a window on.</summary>
public sealed record Site(Uri Address)
{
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

    /// <summary>Whether a stream may go to a server: the site's own, encrypted.</summary>
    public bool Takes(string server) => Uri.TryCreate(server, UriKind.Absolute, out var there) && (there.Scheme, there.Host) == ("rtmps", Address.Host);
}

/// <summary>
/// What a page says to the app: hello; live, with where to and what; another game; whether to follow the player to one, or to have Discord heard; another
/// microphone, muted or not, its gain, its voice evened out or not; listen how loud it is; the game quieter; the picture's quality; go on without the game
/// that was closed; stop.
/// </summary>
internal sealed partial record Said(
    string Type, string Server = "", string Key = "", string Game = "", string Mic = "", double Gain = 0, bool Follow = false, bool Discord = false,
    bool Muted = false, bool Even = false, double Quieter = 0, int Quality = Cast.Best)
{
    /// <summary>The gain asked for, within reason (dB).</summary>
    public double Louder => Math.Clamp(Gain, -20, 20);

    /// <summary>How much quieter the game is to be, within reason (dB).</summary>
    public double Softer => Math.Clamp(Quieter, 0, 30);

    /// <summary>The picture's quality asked for, within reason (kbit/s).</summary>
    public int Kbps => Math.Clamp(Quality, 2500, 20000);

    /// <summary>The stream it asks for: one of this PC's games, to the site's own server; null when it's anything else.</summary>
    public Cast? For(Site site, IEnumerable<Game> games, IEnumerable<Microphone> microphones) =>
        site.Takes(Server) && StreamKey().IsMatch(Key) && games.FirstOrDefault(game => game.Name == Game) is { } picked
            ? new Cast(Server, Key, picked, microphones.FirstOrDefault(microphone => microphone.Id == Mic) ?? Microphone.Default, Louder)
            : null;

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex StreamKey();
}

/// <summary>
/// What the page hears each second: OBS, the PC's games (and the one in front, or last there) and microphones, how the sound and the picture are set,
/// whether Discord is heard (on, off, or missing: it shows no window), the stream, what went wrong.
/// </summary>
internal sealed record State(
    ObsState Obs, IReadOnlyList<GameState> Games, string Front, IReadOnlyList<Microphone> Mics, string Mic, double Gain, bool Even, bool Muted, double Quieter, int Quality,
    bool Follow, string Discord, bool Voices, Live? Live, string Error)
{
    /// <summary>What it is, for the page.</summary>
    public string Type => "state";
}

/// <summary>
/// How loud the microphone was a moment ago (dB: 0 is as loud as can be, -100 nothing at all), on the stream, or as it would be there: the page hears it
/// 20 times a second while there's one, or while it asks for it.
/// </summary>
internal sealed record Level(double Db)
{
    /// <summary>What a voice is held back to on the stream, however loud it comes in (dB).</summary>
    public const double Most = -6;

    /// <summary>What it is, for the page.</summary>
    public string Type => "level";

    /// <summary>The level by the loudest sample, 1 being as loud as can be.</summary>
    public static Level Of(double loudest) => new(Math.Round(20 * Math.Log10(loudest > 1e-5 ? loudest : 1e-5), 1));

    /// <summary>The level by the microphone's own loudest sample, as it would be on a stream: louder by its gain (dB), and held back.</summary>
    public static Level Of(double loudest, double gain) => new(Math.Min(Of(loudest * Math.Pow(10, gain / 20)).Db, Most));
}

/// <summary>OBS: there, or how far its download is, or why it isn't.</summary>
internal sealed record ObsState(bool Ready, double Percent, string Error);

/// <summary>A game to offer: whether it runs, and whether everybody's list has it.</summary>
internal sealed record GameState(string Name, bool Running, bool Known);
