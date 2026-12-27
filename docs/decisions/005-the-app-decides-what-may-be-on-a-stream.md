# 005: The app decides what may be on a stream

Decided 2026-12-26.

Whatever a page asks for, only this gets on a stream:

- the window of a game, and that game's sound: one the app knows, or one that Steam or Epic installed on this PC;
- one of the PC's microphones;
- the sound of Discord, when the player ticked that;
- a text, and pages of the site itself, drawn over the game.

Never the desktop, another window, another program's sound, a camera or a file. A page can't get around that with settings either:
what's captured is filled in by the app, over anything the page says, and no setting of a filter, a source or an encoder may hold
the way to a file. OBS's filters are all there, except the three that open a file or a program: `mask_filter`, `clut_filter`,
`vst_filter`. An encoder's settings are too, except those that are a line of its own words, as those can name a file (`x264opts`).

A stream only goes to the host of the site that's in the window, encrypted (`rtmps://`), with a stream key's 32 digits. That key is
in a file of OBS's as long as the stream is on, and gone after it.

The browser in the window gives no page the camera, the microphone or the screen, and doesn't ask the player about it.

**Why.** The site's pages steer the app. Whoever breaks into the site must not be able to watch or hear more of a player's PC than
the game they're streaming.

Discord is only heard when it's asked for, because the others in the voice chat are on the stream then. It takes a window of
Discord's, opened once: Windows gives a program's sound by its window.
