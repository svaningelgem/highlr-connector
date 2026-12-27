# 004: The site decides how a stream is made, the app has a few functions

Decided 2026-12-26.

The app is a toolbox for the pages in its window: a few functions, which a page calls by name (`hello`, `keep`, `shortcut`,
`keys`, `play`, `listen`, `start`, `change`, `stay`, `stop`, `update`), and a report each second of what's on this PC. The
[README](../../README.md#what-a-page-can-have-done) describes them.

- **The site's:** everything about how a stream is made. Which filters are on what, in which order and how they're set; the
  picture's size, frames and quality; what lies over the game; when the stream stops by itself, or goes over to another game; how
  all that's shown. It's one object, the setup, and can change during a stream.
- **The app's:** what's this PC's own. Which window is the game's, which microphones there are, which graphics card makes the video,
  where OBS is.
- **Kept on the PC, for the site:** what the player set there, their microphone and its volume say (`keep`). The app doesn't look
  into it.
- A new version of the app is only needed for something new from Windows: that's a new function. `can` in the report says which
  there are, so a page knows what it can ask.
- What's in a setup that an older app doesn't know is ignored, and a function it doesn't have is answered with an error.

**Why.** Nobody has to get a new version for what's a change to a page. And how a voice sounds best is found by trying: that takes
minutes on the site.
