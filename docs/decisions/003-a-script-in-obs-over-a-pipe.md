# 003: A script in OBS does what the app says, over a pipe

Decided 2026-12-26.

OBS starts with an empty scene and one script, `highlr.lua`. The app tells it what the scene is to be, all of it each time; the
script makes what's new, changes what's set another way and takes away the rest. What stays the same goes on without a break. It
says how the stream goes twice a second, and how loud everything on it is 20 times a second.

- They talk over a named pipe that only the player's own Windows account can open.
- The script knows nothing of games, microphones or filters: it only knows OBS's sources, filters and settings, by OBS's names.
- What OBS can't do, a filter that needs another graphics card say, is left out and told to the page (`trouble`). The rest goes on.
- Sources aren't moved within the scene: one that's in the wrong place is taken out and put back in front. OBS's window hangs over a
  move while it's still taking in what's new, and the stream can't be stopped any more then.

**Why.** With one way to say everything, a new wish needs no new order, in the app nor in the script.

**Why not obs-websocket**, OBS's own remote control: it listens on the network, so Windows' firewall asks the player about it in the
middle of going live.
