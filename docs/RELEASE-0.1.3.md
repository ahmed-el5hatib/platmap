# Platmap 0.1.3 (Windows, installer)

**Install:** download `platmap-setup-0.1.3.exe` and run it. It installs to
`C:\Program Files\Platmap`, adds a Start menu shortcut and a desktop shortcut, and
appears in Add or Remove Programs with its own uninstaller.

**No install:** `platmap-0.1.3-win-x64.zip` is the same build as a folder, and
`platmap-0.1.3-portable.exe` is the whole app in one file.

## What is new since 0.1.2

**It opens fast, and it is there when it opens.** The scan, the map and the search
index are saved between runs. On the next launch the map is drawn from the saved walk
and search answers from the saved index while the disk is read again in the
background, so nothing stares at you. Measured on a 132,828-file tree on one core: the
map was on screen 0.56 s after the process started, 0.76 s before a fresh walk could
have produced one; the index loaded in 194 ms.

**Search over the whole drive, with the reason for each hit.** Type part of a name or a
folder: every file holding all of the words appears with its size, its folder and why it
matched. Up and Down move, Enter shows the file in its folder, Esc clears, Ctrl+F jumps
to the field.

**Keyboard on the map and the folder view.** Arrows move a selection, Enter goes into
the selected folder, Backspace comes back out. Selection is drawn so you can see it.

**Settings, and a log you can send.** A settings screen: start folder, folders never
proposed for cleanup, folders left out of scans, how many search results to ask for, the
log level. Settings live in `%LOCALAPPDATA%\Platmap`, and so does `platmap.log`, which
rotates at 2 MB and keeps two older files.

**Error states that say what happened.** A folder that does not exist, a folder that
refuses changes, a full drive, a file held open: each gets a sentence that says what
happened, that nothing was moved, and what to do next.

**Small things that mattered:** the map no longer changes colour between launches; the
folder view's columns no longer run together; "Move 1 file" is spelled right.

## What has actually run

Run on Linux under a virtual display: the scan, the map, the folder view, duplicates,
cleanup, the bin and restore, search, settings, the first-run note, the unreadable-folder
card, the missing-folder error state, the read-only-folder refusal (against a real
read-only folder, by clicking the button), keyboard in the map and folder views, and
colour stability across two launches (identical pixels at the same points).

**Not run, and said plainly:**
- Nothing has been launched on Windows, including this installer. The Start menu
  shortcut, the Add or Remove Programs entry and the uninstaller are built but unproven.
- The disk-full message is unit-tested by injecting the failure. It has not been seen on
  a real full drive.
- No screen reader has been used. The controls carry accessible names, checked by
  printing them from the running app, but Narrator has not read them.

## Nothing here deletes a file

Cleanup moves files into a bin inside the folder, every move is journalled before it
happens, and Restore puts a file back where it came from. The kill test stands: 8 runs
killed mid-move, 0 files lost, 3,000 of 3,000 restored byte-identical.
