# 013: A new version takes over while the app is open

Decided 2026-12-27.

A page can have the app go on as its newest release (`update`, 004), at any time, during a stream too. The window, the page in it and
OBS stay as they are: nobody sees or hears it, and the stream misses no picture.

- **The new code is loaded beside the old**, as at the start: only when it's signed, and newer (006). It gets all that's in use: the
  window with the browser in it, OBS and the line to it, and in words how far the stream is.
- **It has to work first.** It looks at the PC, tells the page, hears OBS and answers it. When anything goes wrong with that, the old
  one goes on as if nothing had happened, and the page hears why.
- **The old one isn't unloaded.** It's the way back, and it takes about 1 MB, until the app closes.
- **Only things of Windows, .NET and WebView2 go over, and text**, as each version has types of its own. So the window isn't one of
  ours either. `Program.TakeOverAsync` is where a newer version is asked, and `Program.Kit` what it makes a stream with: those stay
  as they are. A newer version understands what an older one left (`HandOverTests` has the words of version 1.3).
- **It waits** while a stream starts, while OBS is downloaded, and for the end of a stream when the new version comes with another OBS
  or another script in it: a stream keeps what it started with.

**Why.** Nobody has to close the app for a new version, and a mistake can be put right in a stream that's on. OBS is a program of its
own, so the stream goes on whatever the app does. Restarting the app would be less work to make, but it takes the window away, loads
the page again and stops the stream.
