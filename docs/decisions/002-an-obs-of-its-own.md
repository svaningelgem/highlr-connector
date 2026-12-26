# 002: It brings an OBS of its own

Decided 2026-12-24.

The app captures and streams with OBS Studio. It downloads one version of OBS's official portable build from its makers' own
release, checks it against the hash in the app (`ObsBuild.Current`), and unpacks it in its own folder. It runs in the tray, only
during a stream, with settings the app writes before each one.

- An OBS the player installed is never touched. It has to be closed during a stream: only one OBS can capture a game.
- A newer OBS is a new version of the app, tried first: OBS's settings files and its script functions aren't promised to stay as
  they are.
- OBS closes with the app, also when that crashes: no stream goes on without a way to stop it.

**Why.** OBS captures games and makes their video better than anything we'd write. A player doesn't have to install it or set it up.

**Why not inside the app** (`libobs`): the app would get OBS's licence, the GPL, and each update of OBS would be ours to build.
