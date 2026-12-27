# Highlr for Windows

## [⬇ Download Highlr.exe](https://github.com/svaningelgem/highlr-connector/raw/download/Highlr.exe)

Stream your game to your [Highlr](https://highlr.com) account. Open the app, log in, pick the game, press **Go live**.
Highlr sends the stream on to YouTube and Twitch, and makes clips of your Fortnite games.

Highlr.exe is one file: open it, there's nothing to set up. It puts itself in a folder of its own and in your Start menu, so you can delete the
download. On your desktop too if you want: it asks once, and the ⚙ at the top right has it for later. It brings its own
[OBS Studio](https://obsproject.com), and it keeps itself up to date, so you download it once. Windows doesn't know it yet, so it may warn you the
first time: choose More info, Run anyway.

- **Your account is the website**, shown in the app's window: your platforms, the thumbnails of your lives, your clips and your
  chat. How your stream is made is up to the website too, so most of what's new there needs no new app. Only a platform's own login
  page opens in your browser, because Google allows no other way; then you're back in the app. A payment opens there too.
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
- **Mute yourself or clip that without leaving your game**: pick a key for each under the ⚙ at the top right. "Clip that" makes a clip of the last half
  minute, in any game. A soft sound says it worked; your viewers don't hear it.
- **You hear when you're live**, and when it's over, whoever started it: from your phone, say. The window's title says it too.
- **Close the game and the stream stops**, two minutes later: the app shows itself with the time left. A game that crashed can come
  back in the meantime, or you keep the stream on with a button.
- **The video** is made by your graphics card (NVIDIA, AMD or Intel): 1080p at 60 frames per second, 12 Mbit/s, or
  less if your connection can't take that.

It needs Windows 10 (version 2004) or 11, 64-bit, and about 700 MB of disk space.

## What it does on your PC

Everything is in `%LOCALAPPDATA%\Highlr`; to remove the app, delete that folder and the shortcuts to it, in your Start menu and on your desktop.

| | |
|---|---|
| `Highlr.exe` | The app. This is the one that runs, whichever Highlr.exe you open: a newer one, a download say, is copied here first, whatever it's called there. A shortcut you made to a download, on your desktop, in your Start menu or on your taskbar, leads here from then on. |
| `obs-<version>` | OBS Studio, downloaded the first time from its makers' own release and checked against the hash in the app. It starts when you go live and closes when you stop, with settings of its own: an OBS you installed yourself isn't touched. Close yours while you stream with Highlr, because only one can capture the game. |
| `browser` | The website's cookies: they keep you logged in. |
| `Highlr.dll`, and with `.sig` and `.etag` | The app's newest code, its signature, and which one it is. Each time you open the app it asks this repository for its latest release. If that's another one, the app downloads it (0.3 MB), and runs it if it's signed with Highlr's key. With "Update while it's open" ticked, under the ⚙, it does so at once when there's a new one, during a stream too. |
| `errors.txt` | What went wrong inside the app, if anything ever did: for whoever helps you. |
| `settings.json` | What the Go live tab keeps on this PC: the microphone you used last and how loud it goes, how loud the game is, the picture's quality, which boxes you ticked. |

If the app closes or crashes, its OBS closes too, so a stream never goes on without a way to stop it.

The website can't get at more of your PC than this. The app decides what may be on a stream: a game's window and its sound, one microphone, Discord, and
what the website itself draws over them. Your desktop, other windows and your files never are, whatever the website asks for, and a stream only goes to the
website you're on.

## For developers

```
dotnet build
dotnet test
dotnet publish src/Highlr -o artifacts     # Highlr.exe, .NET included
Highlr.exe --site https://example.com      # another server than highlr.com
```

| | |
|---|---|
| `Program`, `Newest` | the start: the newest release's code, in the place of the one in Highlr.exe, or of the one that's open |
| `Installed`, `Shortcut` | Highlr.exe in the app's folder: the newest that was opened, in the place of any other; the shortcuts to it, the player's own too |
| `MainWindow` | the window: the site in [WebView2](https://developer.microsoft.com/microsoft-edge/webview2/), and what its pages can have done |
| `Site` | which addresses are the site's, and the messages to and from its pages |
| `Setup`, `Scene` | a stream as the page wants it; what OBS gets to hear of that, and what may be on a stream at all |
| `WayBack` | where the browser comes back to from a platform's login: a port of this PC, which nothing else can reach |
| `Streamer` | a stream, from start to end: tries the encoders, watches OBS, follows the game's window |
| `Follower`, `Closing` | when the player went over to another game, or closed the one that's streamed |
| `ObsFolder`, `ObsSettings` | OBS's download, and the profile written before each stream |
| `ObsLink`, `highlr.lua` | the line to OBS, a pipe: a script in it makes the scene what it's told, and says how the stream goes and how loud everything on it is |
| `Keys` | the keys that are heard while a game is in front |
| `Ear`, `Loudness` | how loud the microphone is while there's no stream, and what OBS's filters would make of that |
| `Games`, `Hardware`, `Desktop` | the games, microphones, graphics cards and windows of this PC |

Why it's built like this is in [docs/decisions](docs/decisions).

### What a page can have done

The site knows how a stream is best made; the app knows this PC, and has a few functions. A page of the site (and of no other) calls
one with `window.chrome.webview.postMessage`:

| Message | |
|---|---|
| `{"type": "hello"}` | A page is there: the games are looked up again, and it gets a `state` at once. |
| `{"type": "keep", "settings": {...}}` | Keeps the page's settings on this PC, instead of those before. Every `state` has them. |
| `{"type": "shortcut", "place", "there"}` | Puts a shortcut to the app in that place (`there`: true), or takes it away: `desktop`, or `menu`, the Start menu. |
| `{"type": "start", "server", "key", "setup", "away"}` | Streams that setup. The server has to be `rtmps://` on the site's own host, the key 32 hexadecimal digits. With `away` the app's window makes way for the game, which gets the focus. |
| `{"type": "change", "setup"}` | Makes the stream that's on like that from now on, without a break: everything but the picture's size and frames per second. |
| `{"type": "stop"}` | Stops the stream. |
| `{"type": "stay"}` | Goes on without the game that was closed. |
| `{"type": "update"}` | Goes on as the newest release, if that's another one: in the same window, with the same page and the stream that's on. When that one doesn't work here, or has to wait, this one goes on and says why. |
| `{"type": "keys", "keys": {"mute": {"code": 120, "with": 0}}}` | Listens to these keys from now on, whatever is in front, and to none of those before. Each by a name of the page's: `code` is Windows' number for the key, `with` the sum of Alt (1), Ctrl (2), Shift (4) and the Windows key (8). None that writes something, eight at most. |
| `{"type": "play", "sound"}` | Plays a sound to the player: a WAV file in base 64. The stream doesn't have it. |
| `{"type": "listen", "source"}` | Says how loud that microphone would be on a stream, for the next 10 seconds: the page asks again as long as it shows it. |

With an `"id": 7` the app answers once it's done: `{"type": "answer", "id": 7, "error": ""}`, or why it couldn't.

A setup is all there is to a stream:

```json
{"game": "Fortnite", "follow": 5, "closing": 120,
 "picture": {"width": 1920, "height": 1080, "fps": 60, "kbps": 12000, "encoders": {"obs_x264": {"preset": "faster"}}},
 "sources": [
   {"name": "Game", "kind": "game"},
   {"name": "Game sound", "kind": "game sound", "filters": [{"name": "Gain", "kind": "gain_filter", "settings": {"db": -6}}]},
   {"name": "Mic", "kind": "microphone", "device": "default", "muted": false},
   {"name": "Discord", "kind": "program", "program": "Discord"},
   {"name": "Chat", "kind": "page", "page": "/overlay", "place": {"x": 1500, "y": 40, "width": 400, "height": 600}}]}
```

- `follow`: so many seconds another game has to be played, full screen in front, before the stream goes over to it; 0: never.
  `closing`: so many seconds the stream goes on after its game was closed; 0: until it's stopped.
- `encoders`: more settings for what makes the video, by OBS's name for it. Which one that is, the app picks by the graphics card.
- `sources`, from the back to the front, each with a name of its own. The `kind` is one of these: `game` and `game sound` (its
  window, whichever it is), `microphone` (`device`, one of the state's), `program` (`program`: only Discord), `text`, and `page` (a
  page of the site's, drawn by OBS's browser). Nothing else gets on a stream.
- Each source may have `settings` (OBS's own for it; what's captured isn't one of them), `muted`, `volume` (dB), `delay` (ms, for
  its sound), `mono`, `place` (in pixels; all of the picture without it), and `filters`: OBS's own, by OBS's names and with OBS's
  settings. The three that open a file or a program aren't there: `mask_filter`, `clut_filter`, `vst_filter`.

The app tells the page this each second, and the site's server gets it from there, for the Go live tab in another browser:

```json
{"type": "state", "version": "1.2.0", "can": ["hello", "keep", "shortcut", "keys", "play", "listen", "start", "change", "stay", "stop", "update"],
 "obs": {"ready": false, "percent": 43.4, "error": ""},
 "pc": {"windows": "10.0.19045.0", "cards": ["PCI\\VEN_10DE&DEV_2684"], "screens": [{"width": 2560, "height": 1440, "main": true}],
        "microphones": [{"name": "Windows' default microphone", "id": "default"}]},
 "games": [{"name": "Minecraft", "running": true, "known": true}], "front": "Minecraft",
 "programs": [{"name": "Discord", "there": true}], "voices": false,
 "shortcuts": {"menu": true, "desktop": false}, "keys": ["mute"], "kept": {}, "error": "", "setup": {"game": "Minecraft", "sources": [...]},
 "live": {"game": "Minecraft", "seconds": 12.5, "kbps": 12021, "dropped": 0, "frames": 750, "reconnecting": false, "closing": null, "trouble": ""}}
```

`can` has the functions this app knows. `front` is the running game whose window is the nearest to the front. A program that's
`there` can be heard: it has a window, or had one during this stream. `voices`: Minecraft's own voice chat is on. `keys` has those that
are listened to. `live` is null while there's no stream, and all zero while one starts; its `closing` has the seconds before it stops, once
its game was closed; its `trouble` what OBS couldn't do of the setup, a filter that needs another graphics card say. `setup` is how the
stream that's on is made, whole, for a page to send back changed; null without one.

How loud everything is comes 20 times a second, during a stream as it goes out: the loudest sample of each source since the last
time, in dB; -100 is nothing at all, or muted.

```json
{"type": "level", "db": {"Mic": -23.4, "Game sound": -31}}
```

A key that's pressed: `{"type": "key", "name": "mute"}`.

When the stream goes over to another game, the app tells the site itself, whatever page is open: `POST /start` with `game=`, the
stream key in `X-Highlr-Key`.

A platform's login goes to the player's browser. The app adds `app=<port>` to the site's `/oauth/<platform>`, follows it to the platform's
address, and opens that in the browser. After the login the site sends the browser to `http://127.0.0.1:<port>/?connected=<word>`, and
the app takes the login at `/connect/finish?state=<word>` with its own login. So it's always for the app's account.

### A release

A tag `v<version>` makes a release: the app's code, `Highlr.dll`, which every Highlr.exe out there runs from then on, and its signature. The
key for that is the secret `RELEASE_KEY` of the repository's environment `release`, which only a `v*` tag gets to. Its public half and the
release's address are in `Releases.Current`: a fork needs its own.

`Highlr.exe` isn't in a release. It's the only file of the branch `download`, and the workflow of that name makes it again when a part of its
own changes: how it starts, its libraries, its icon. For a newer .NET, run that workflow by hand. Its file version is when it was made: that's how the
newer of two is known. An older Highlr.exe goes on with the newest release, until one is made for a newer .NET: then it has to be downloaded again.

### A new OBS

`ObsBuild.Current` has the version, its address and its SHA-256. Try a stream with it before a release: the app writes OBS's settings
files itself, and their format isn't promised to stay. Look at its filters too: `Scene` names those a page may use, none that open a file or a program.

## Licence

[MIT](LICENSE). OBS Studio is a separate program with a licence of its own (GPL-2.0): the app downloads it from the OBS Project and
runs it as it is.
