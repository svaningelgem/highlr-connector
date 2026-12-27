# 006: The app's code comes from signed releases, when there's a new one

Decided 2026-12-26.

All of the app's own code is one file, `Highlr.dll` (0.3 MB), in this repository's releases. Each time Highlr.exe opens, it asks
GitHub for the newest one, with the mark (ETag) of the one it has. When that's still the newest, GitHub says so and sends nothing.
Else Highlr.exe downloads it, checks its signature, keeps it, and runs it. While the app is open a page can ask for the same (013).

- Only code signed with Highlr's key runs. The public half is in Highlr.exe; the other half is a secret of the release workflow,
  which only a `v*` tag gets to. What it signs is built apart from the tests, so nothing of theirs, or of their packages, was near it.
- Without a connection, the one that's kept runs; without that, the code Highlr.exe came with.
- A release that's taken back is taken back here too: the newest is whichever GitHub says is.
- `Program.Run(string[])` is where Highlr.exe calls the new code: any Highlr.exe there is looks for that, so it stays as it is.

**Why.** Updating is nobody's job, and nothing's downloaded for nothing. The signature means that whoever gets into the site, or
between a PC and GitHub, can't have a PC run anything that wasn't ours: at worst an older release.
