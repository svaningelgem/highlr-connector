# 014: Keys from inside a game, and a sound back

Decided 2026-12-27.

A page can have the app listen to keys whatever program is in front (`keys`, 004), and hears which one was pressed. What that does is
the page's. It can answer with a sound (`play`), which only the player hears.

- **No key that writes something** is ever listened to: no letter, digit, sign or space, unless Ctrl, Alt or the Windows key is held
  with it. F keys, Pause and the like are fine. Eight at most.
- Windows gives such a key to the app alone meanwhile, so the page asks for them only while a stream is on. One that another program
  has is refused, and the page hears so.
- A change to what's on a stream goes to OBS at once, not at its next word: a muted microphone is muted.
- **The app itself says when a stream starts and when it's over**: with a sound of its own, and in the window's title. No page can
  leave that out.

**Why.** With one screen the player can't see the page while they play. Windows' own hot keys work in games, also in one that runs as
administrator, and need no look at what's typed. A page that could ask for any key could read along with everything typed on the PC,
and whoever gets into the site is no more to be trusted here than with the stream (005). A stream can be started from a phone, or by
somebody who got into the site: the one who sits at the PC always hears it.
