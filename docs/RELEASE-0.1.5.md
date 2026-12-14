# Platmap 0.1.5 (Windows, installer)

**Install:** download `platmap-setup-0.1.5.exe` and run it. It installs to
`C:\Program Files\Platmap`, adds a Start menu shortcut and a desktop shortcut, and
appears in Add or Remove Programs with its own uninstaller.

**No install:** `platmap-0.1.5-win-x64.zip` is the same build as a folder, and
`platmap-0.1.5-portable.exe` is the whole app in one file.

## What is new since 0.1.4

**Copy, cut and paste between folders.** Ctrl+C holds the picked rows, Ctrl+X holds them
to move, Ctrl+V puts them into the folder on screen, and the line above the rows says what
landed and how big it is. A folder copies with everything inside it, and every copy and
move goes through the same journal as a delete: written and flushed before the file system
is touched. A name that is already in the destination stops that item instead of
overwriting it, and the sentence names the file and the reason; the rest of the batch still
goes.

**The folder list is the whole folder.** The list used to come from the scan, which keeps
only a folder's largest twelve files so a big drive fits in memory: `/usr/lib` showed 68
rows for 83 entries, and files any other file manager shows were not there at all. The
folder view now reads the folder itself when you open it, so every entry is listed, sizes
and modified times are current, and dotfiles appear. A folder the scan never measured shows
a dash instead of a false 0 B.

**An empty folder is in the list, and Enter goes into it.** A folder with nothing in it
used to be dropped by the walk, so a folder you had just made vanished the moment it was
created and there was no way to put anything into it. Empty folders are listed now (0 B,
0 items, no tile on the map), Enter walks into them instead of handing them to the system,
and after Ctrl+Shift+N the new folder is the row that is selected.

## What has actually run

Run on Linux under a virtual display, driven by real key presses and clicks: the scan, the
map, the folder view over `/usr/lib` (83 entries, 2.8 GB) and over a home folder, copy and
paste between folders, cut and paste, the empty-folder flow (make a folder, open it, paste
into it), and every refusal path by hand.

170 tests pass, including the copy and paste rules (bytes in both places, the journal, a
taken name, a folder into itself, a folder with its contents, a missing file among the
batch) and the listing rules (twenty files listed when the scan kept two, size and time
from the disk, a folder the scan never saw, a dotfile, an unreadable folder, a folder that
is gone).

**Not run, and said plainly:**
- Nothing has been launched on Windows, including this installer. The Start menu
  shortcut, the Add or Remove Programs entry and the uninstaller are built but unproven.
- The disk-full message is unit-tested by injecting the failure. It has not been seen on
  a real full drive.
- No screen reader has been used.

## Nothing here deletes a file

Delete and cleanup move files into a bin inside the folder, every move is journalled
before it happens, and Restore puts a file back where it came from. Copy and move write to
the same journal. The kill test stands: 8 runs killed mid-move, 0 files lost, 3,000 of
3,000 restored byte-identical.
