# 007: Highlr.exe is downloaded once, and puts itself in the app's folder

Decided 2026-12-26.

`Highlr.exe` (50 MB) has .NET in it, and the part that gets the newest code. It's the only file of the branch `download`, without a
past, and the README links to it there. A workflow makes it again when a part of its own changes: how it starts, its libraries, its
icon. It isn't in the releases.

A copy is in the app's folder, always as `Highlr.exe`, and in the Start menu. That's the one that runs, whichever is opened:

- A newer one is copied there first, whatever it's called and wherever it is. Newer means made later: its file version is when that
  was. An older one changes nothing.
- While the app is open its copy can't be replaced: a newer one that's opened says so.
- When it can't be copied or started there, the one that was opened runs.

A shortcut on the desktop is only there if the player wants one. The site asks once, and has a box to tick for later: the app makes
the shortcut or takes it away (`shortcut`, 004).

A player may have made one before, to the download. Where it leads says whether it's a shortcut to Highlr, not its name. Each time the
app opens, those on the desktop, in the Start menu and on the taskbar that lead to another `Highlr.exe` are made to lead to the
copy, and otherwise stay as they are.

All of this is in the newest code (006), not in the part that's downloaded once: so it can change, and a Highlr.exe from before it
does it too.

An older Highlr.exe goes on with the newest code, until that's made for a newer .NET than it has: then it has to be downloaded
again, and opened.

**Why.** It hardly ever changes, so there's one place for it and one link that stays right. A branch without a past keeps the
repository small. A browser calls a second download `Highlr (1).exe`, and downloads get cleaned up: the copy keeps its name and its
place, so the Start menu and the taskbar go on finding it. That takes no installer and no administrator. It's a copy, so nobody's
download disappears. Every program is in the Start menu; a desktop is its owner's. And their own shortcut
shouldn't break once they delete a download they don't need any more.
