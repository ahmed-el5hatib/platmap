# Platmap 0.1.1 (Windows, installer)

**Install:** download `platmap-setup-0.1.1.exe` and run it. It installs to
`C:\Program Files\Platmap`, adds a Start menu shortcut and a desktop shortcut, and
appears in Add or Remove Programs with its own uninstaller.

**No install:** `platmap-0.1.1-win-x64.zip` is the same build as a folder, and
`platmap-0.1.1-portable.exe` is the whole app in one file.

Either way, Platmap opens its own window. It is a native desktop application: no
browser, no local web server, no localhost address.

```
platmap.exe                  reads C:\ by default
platmap.exe D:\              reads another drive
platmap.exe D:\Projects      reads one folder
```

## What is in it

- **Storage map.** A treemap of the folder, where a tile's area is exactly the
  bytes it stands for. Double click a tile to go inside.
- **Folder view.** The same folder as a list: size, share of the folder, item
  count, modified time. Double click to descend.
- **Duplicates.** Size groups, then a 64 KB head hash, then a full hash. Each row
  names the copy that is kept and the copy that would move.
- **Cleanup, bin and restore.** Review what could go, move it into a bin inside the
  folder, and put any of it back with Restore. Every move is written to a journal
  before the file is touched, and every file is re-read and re-hashed at the moment
  of the move.

Not in this build, and not pretending otherwise: search, timeline, snapshots,
organizer, an undo screen, settings, and any keyboard access beyond the mouse.

## What has been run, and where

**On Windows: nothing.** This build has never been launched on Windows. It is
compiled for Windows from the same code that runs on Linux, and the window in the
screenshots is the real window of this same program running on Linux.

**The installer has not been executed anywhere.** It was built with NSIS from this
build, and its contents were verified by unpacking it: 217 files, including
`platmap.exe`, and the Start menu shortcut, uninstall registry entries and
uninstaller are written by the script. That the script runs correctly on Windows
is unverified until someone runs it.

**On Linux, run and measured:**

- The scanner: 132,828 files, 6,605,160,495 bytes, 0.4 s, about 325,000 files/s.
- The map: 8 tiles filling exactly 600,000 units, zero overlapping pairs, worst
  area error 2e-16.
- Duplicates on that tree: 1,327 groups, 674.5 MB recoverable, 33,651 files hashed.
- Cleanup end to end: plan, move to the bin, restore, and a tampered file refused
  with the reason recorded.
- The journal under kill: 8 runs of 3,000 files, SIGKILL mid-loop, zero files lost,
  zero open intents after recovery, 3,000 of 3,000 restored byte-identical.
- 66 unit tests, all on the core. None on the window.

**Not proven anywhere:** Windows path behaviour, the junction refusal (its test
runs when the suite is run on Windows), how fast a real NTFS drive scans, high-DPI
rendering, and paths longer than 260 characters.

## The safety model

Nothing in this build deletes a file. Cleanup moves files into `.platmap-bin` inside
the scanned folder; the journal records an intent before every move and the outcome
after it; a run killed in the middle is recovered on the next start and reported
rather than guessed. Files matched on a prefix hash are labelled that way and are
never offered for cleanup.

## If something goes wrong

Uninstall from Add or Remove Programs, or run `uninstall.exe` in the install
folder. A scanned folder keeps its own `.platmap-bin`; delete it only after
restoring anything you want back.
