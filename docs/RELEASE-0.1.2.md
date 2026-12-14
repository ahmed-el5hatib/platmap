# Platmap 0.1.2 (Windows, installer)

**Install:** download `platmap-setup-0.1.2.exe` and run it. It installs to
`C:\Program Files\Platmap`, adds a Start menu shortcut and a desktop shortcut, and
appears in Add or Remove Programs with its own uninstaller.

**No install:** `platmap-0.1.2-win-x64.zip` is the same build as a folder, and
`platmap-0.1.2-portable.exe` is the whole app in one file.

```
platmap.exe                  reads C:\ by default
platmap.exe D:\              reads another drive
platmap.exe D:\Projects      reads one folder
platmap.exe . --view=search  opens straight on the search field
```

## What is new in 0.1.2

**Search, in the window.** One field over the whole drive. Type part of a name or a
folder, and every file that holds all of the words appears with its size, its folder,
and the reason it matched: the name is exactly this, the name starts with it, a word
in the name starts with it, the name contains it, or the folder path contains it.

Up and Down move the selection, Enter shows the file in its folder, Esc clears the
field, Ctrl+F jumps to it from anywhere in the window.

Search sits on a word index, so a query does not get slower as the drive fills, for
the words people actually type. Measured on a Linux tree of 132,828 files, one core:

| Query | Plain scan | With the index |
| --- | --- | --- |
| `font` (200 matches) | 41 ms | 7.7 ms |
| `egypt` (3 matches) | 44 ms | 2.5 ms |
| `python` (matches most of the drive) | 63 ms | 63 ms, same path |

A word that matches more than a tenth of the drive falls back to the plain scan, so
the answers are identical either way; a test compares both paths on the same queries.

## What has actually run

Screenshots in [docs/screenshots](screenshots): `search-light.png` (a query answered
in the window) and `search-keyboard-light.png` (after two Down presses, the selection
on the third row).

Run on Linux under a virtual display: the scan, the storage map, the folder view,
duplicates, cleanup and restore, and search. Typing a query and Up/Down in the result
list are exercised. Enter (show the file in its folder) and Ctrl+F are written but
have not been exercised yet.

**Nothing here has been run on Windows.** Neither the app nor the installer has been
launched on Windows, so the Start menu shortcut, the Add or Remove Programs entry and
the uninstaller are built but unproven. Treat this as a build to try, not as finished
software.

## Known limits

- The index is built in memory each time the window opens (about 1.4 s for 132,828
  files, in the background, so the window stays usable). It is not saved between runs
  yet.
- The whole drive is read at start. On a full drive that is a few seconds.
- Sizes are binary: 1 MB is 1,024 × 1,024 bytes.
- The interface is light only; there is no dark theme in the app yet.

## Nothing here deletes a file

Cleanup moves files into a bin inside the folder, every move is journalled before it
happens, and Restore puts a file back where it came from. The kill test stands: 8 runs
killed mid-move, 0 files lost, 3,000 of 3,000 restored byte-identical.
