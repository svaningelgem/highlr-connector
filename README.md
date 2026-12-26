# Highlr for Windows

## [⬇ Download Highlr.exe](https://github.com/svaningelgem/highlr-connector/raw/download/Highlr.exe)

Stream your game to your [Highlr](https://highlr.com) account. Open the app, log in, pick the game, press **Go live**.
Highlr sends the stream on to YouTube and Twitch, and makes clips of your Fortnite games.

Highlr.exe is one file: start it, there's nothing to install or set up. It brings its own [OBS Studio](https://obsproject.com), and it keeps
itself up to date, so you download it once. Windows doesn't know it yet, so it may warn you the first time: choose More info, Run anyway.

- **Your account is the website**, shown in the app's window: your platforms, the thumbnails of your lives, your clips and
  your chat. Only a platform's own login page opens in your browser, because Google allows no other way; then you're back in the
  app. A payment opens there too.
- **The Go live tab** knows your PC: which game runs, your microphones, and the games Steam and Epic installed. While the app is open
  you find it on the website in any other browser too, so you can go live and stop from your phone.
- **Press Go live and you're in your game**: it gets the focus, and the app makes way: it fills your other screen, if you have one.
- **On the stream**: the game's window, the game's sound and your microphone. Nothing else on your PC shows or can be
  heard. (A game's own voice chat is part of its sound. For Minecraft's, the app warns you.)
- **See how loud you are**: a strip under your microphone on the Go live tab lights up while you talk, from blue (too soft) over green (good) to red
  (too loud), with the volume under it. During a stream it shows what your viewers get. Before one the app listens to your microphone for that,
  only while you have the tab in front of you; nothing of what it hears is kept or sent, only how loud it is.
- **Whisper or scream, your viewers hear you**: the app evens out your voice, with OBS's own filters. A whisper goes up, a scream goes down, and a room's
  noise doesn't come along. Other soft sounds do: if your viewers hear your speakers, untick the box.
- **Discord only if you want it**: tick the box on the Go live tab, before or during a stream, and everyone in your voice chat can be
  heard on it. It has to be Discord's own app, not a browser, with its window opened once: Windows gives no sound of a program that only
  sits next to the clock.
- **Go over to another game while you're live**, with a button on the Go live tab. Your lives get its title and thumbnail, Twitch its
  category. Tick the box there and the stream goes along by itself, once another game is full screen in front for 5
  seconds. Your browser and your desktop never get on the stream that way, and Minecraft waits for your click while its voice chat is on.
- **Change your mind while you're live**: the title, the microphone and how loud it is, how loud the game is, the picture's quality, or mute
  yourself. The stream goes on meanwhile, without a break. A voice that gets too loud is held back before it distorts.
- **Close the game and the stream stops**, two minutes later: the app shows itself with the time left. A game that crashed can come
  back in the meantime, or you keep the stream on with a button.
- **The video** is made by your graphics card (NVIDIA, AMD or Intel): 1080p at 60 frames per second, 12 Mbit/s, or
  less if your connection can't take that.

It needs Windows 10 (version 2004) or 11, 64-bit, and about 600 MB of disk space.

## What it does on your PC

Everything is in `%LOCALAPPDATA%\Highlr`; to remove the app, delete that folder and `Highlr.exe`.

| | |
|---|---|
| `obs-<version>` | OBS Studio, downloaded the first time from its makers' own release and checked against the hash in the app. It starts when you go live and closes when you stop, with settings of its own: an OBS you installed yourself isn't touched. Close yours while you stream with Highlr, because only one can capture the game. |
| `browser` | The website's cookies: they keep you logged in. |
| `Highlr.dll`, `Highlr.dll.sig` | The app's newest code, and its signature. Each time you open the app it gets them from this repository's latest release, and runs that code if it's newer than its own and signed with Highlr's key. |
| `settings.json` | The microphone you used last, how much louder it goes and whether your voice is evened out, how much quieter the game goes, the picture's quality, whether the stream goes along to another game, and whether Discord is heard on it. |

If the app closes or crashes, its OBS closes too, so a stream never goes on without a way to stop it.

## For developers

```
dotnet build
dotnet test
dotnet publish src/Highlr -o artifacts     # Highlr.exe, .NET included
Highlr.exe --site https://example.com      # another server than highlr.com
```

| | |
|---|---|
| `Program`, `Newest` | the start: the newest release's code, in the place of the one in Highlr.exe |
| `MainWindow` | the window: the site in [WebView2](https://developer.microsoft.com/microsoft-edge/webview2/), and the messages to and from its page |
| `Site` | which addresses are the site's, what a page may ask for, what it's told |
| `WayBack` | where the browser comes back to from a platform's login: a port of this PC, which nothing else can reach |
| `Streamer` | a stream, from start to end: tries the encoders, watches OBS, follows the game's window |
| `Follower`, `Closing` | when the player went over to another game, or closed the one that's streamed |
| `ObsFolder`, `ObsSettings` | OBS's download, and the profile and scene written before each stream |
| `ObsLink`, `highlr.lua` | the line to OBS: a script in it reports twice a second, how loud the microphone is 20 times a second, and takes orders, over a pipe |
| `Ear` | how loud the microphone is while there's no stream |
| `Evener` | what evens out the voice: the filters for OBS, and the same sums for `Ear` |
| `Games`, `Hardware`, `Desktop` | the games, microphones, graphics cards and windows of this PC |

### The page and the app

Only pages of the site itself are heard. The app sends the page this each second (`window.chrome.webview`), and the site's server gets it from
there, for the Go live tab in another browser:

```json
{"type": "state",
 "obs": {"ready": false, "percent": 43.4, "error": ""},
 "games": [{"name": "Minecraft", "running": true, "known": true}], "front": "Minecraft",
 "mics": [{"name": "Windows' default microphone", "id": "default"}],
 "mic": "default", "gain": 0, "even": true, "muted": false, "quieter": 0, "quality": 12000, "follow": false, "discord": "off", "voices": false, "error": "",
 "live": {"game": "Minecraft", "seconds": 12.5, "kbps": 12021, "dropped": 0, "frames": 750, "reconnecting": false, "closing": null}}
```

`front` is the running game whose window is the nearest to the front. `discord` is `off`, `on`, or `missing`: wanted, but there's no window
of it to hear it by. `live` is null while there's no stream, and all zero while one
starts; its `closing` has the seconds before it stops, once its game was closed.

How loud the microphone is comes 20 times a second while there's a stream, or while the page asks for it: its loudest sample since the last
time, in dB, as the stream gets it, or would. That's never above -6, where a voice is held back; -100 is nothing at all, or muted.

```json
{"type": "level", "db": -23.4}
```

The page sends:

| Message | |
|---|---|
| `{"type": "hello"}` | it's there: the games are looked up again |
| `{"type": "live", "server", "key", "game", "mic", "gain"}` | stream that game. The server has to be `rtmps://` on the site's own host, the key 32 hexadecimal digits |
| `{"type": "game", "game"}` | the stream that's on goes over to that game |
| `{"type": "follow", "follow"}` | whether it does so by itself when another game is played |
| `{"type": "discord", "discord"}` | whether Discord is heard on the stream, also on the one that's on |
| `{"type": "mic", "mic"}` | another microphone, by its id |
| `{"type": "gain", "gain"}` | the microphone louder by so many dB, or softer: -20 to 20 |
| `{"type": "listen", "mic"}` | say how loud that microphone is for the next 10 seconds, if there's no stream: the page asks again as long as it shows it |
| `{"type": "even", "even"}` | whether the voice is evened out: a whisper up, a scream down |
| `{"type": "muted", "muted"}` | whether the microphone is muted: each stream starts with it on |
| `{"type": "quieter", "quieter"}` | the game quieter by so many dB |
| `{"type": "quality", "quality"}` | the picture's quality, in kbit/s |
| `{"type": "keep"}` | go on without the game that was closed |
| `{"type": "stop"}` | stop the stream |

All of these change the stream that's on, within a second. When it goes over to another game, the app tells the site itself, whatever page is open: `POST /start` with `game=`, the
stream key in `X-Highlr-Key`.

A platform's login goes to the player's browser. The app adds `app=<port>` to the site's `/oauth/<platform>`, follows it to the platform's
address, and opens that in the browser. After the login the site sends the browser to `http://127.0.0.1:<port>/?connected=<word>`, and
the app takes the login at `/connect/finish?state=<word>` with its own login. So it's always for the app's account.

### A release

A tag `v<version>` makes a release: the app's code, `Highlr.dll`, which every Highlr.exe out there runs from then on, and its signature. The
key for that is the secret `RELEASE_KEY` of the repository's environment `release`, which only a `v*` tag gets to. Its public half and the
release's address are in `Releases.Current`: a fork needs its own.

`Highlr.exe` isn't in a release. It's the only file of the branch `download`, and the workflow of that name makes it again when a part of its
own changes: how it starts, its libraries, its icon. For a newer .NET, run that workflow by hand. An older Highlr.exe goes on
with the newest release, until one is made for a newer .NET: then it has to be downloaded again.

### A new OBS

`ObsBuild.Current` has the version, its address and its SHA-256. Try a stream with it before a release: the app writes OBS's settings
files itself, and their format isn't promised to stay.

## Licence

[MIT](LICENSE). OBS Studio is a separate program with a licence of its own (GPL-2.0): the app downloads it from the OBS Project and
runs it as it is.
