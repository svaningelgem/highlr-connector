# 010: The graphics card makes the video

Decided 2026-12-24.

The app tries OBS's encoders in this order and stays with the first that gets a stream going: NVIDIA's, AMD's, Intel's, each when
there's such a card, and the processor's (x264) last. A keyframe comes every 2 seconds, as YouTube and Twitch want it. The picture's
size, frames per second and quality come from the page's setup, and so can more settings for an encoder, by its name in OBS.

**Why.** The graphics card has a part of its own for this, so the game hardly notices. Which card there is differs per PC, so that's
the app's to find out.
