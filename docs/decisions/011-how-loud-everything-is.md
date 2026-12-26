# 011: The page hears how loud everything is

Decided 2026-12-26.

20 times a second the page gets the loudest sample of each source on the stream. During a stream the script in OBS reads it as it
goes out: after the filters, the volume and the mute, so it's what the viewers get.

Before a stream there's no OBS. The app listens to the microphone itself then, only while the page asks for it (each request lasts
10 seconds), and does what OBS's filters would do, a sample at a time, with the same sums as OBS: gain, limiter, compressor,
expander, upward compressor. Other filters are left out of it. Only how loud it is leaves the app, never the sound.

**Why.** A player sees that they're heard, and how a setting changes that, before anybody watches.

**Why not in the page itself**, through the browser: a browser opens a microphone as if for a call. Windows turns all other sound
down for that, the game's too, and what the browser hears isn't what OBS hears.
