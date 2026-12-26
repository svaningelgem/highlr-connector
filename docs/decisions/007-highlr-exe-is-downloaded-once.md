# 007: Highlr.exe is downloaded once, from a branch of its own

Decided 2026-12-25.

`Highlr.exe` (50 MB) has .NET in it, and the part that gets the newest code. It's the only file of the branch `download`, without a
past, and the README links to it there. A workflow makes it again when a part of its own changes: how it starts, its libraries, its
icon. It isn't in the releases.

An older Highlr.exe goes on with the newest code, until that's made for a newer .NET than it has: then it has to be downloaded
again.

**Why.** It hardly ever changes, so there's one place for it and one link that stays right. A branch without a past keeps the
repository small.
