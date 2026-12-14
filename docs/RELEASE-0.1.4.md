# Platmap 0.1.4 (Windows, installer)

**Install:** download `platmap-setup-0.1.4.exe` and run it. It installs to
`C:\Program Files\Platmap`, adds a Start menu shortcut and a desktop shortcut, and
appears in Add or Remove Programs with its own uninstaller.

**No install:** `platmap-0.1.4-win-x64.zip` is the same build as a folder, and
`platmap-0.1.4-portable.exe` is the whole app in one file.

## What is new since 0.1.3

**A file manager you can work in, not only look at.** Open a file with Enter or a double
click and it goes to whatever Windows uses for it. Delete moves the row into the bin: the
first press arms it and says what will happen, the second does it, and Restore puts the
file back. F2 renames the row with the extension left out of the selection;
Ctrl+Shift+N makes a folder; both are written to the journal before the file system is
touched, and a refused name says which rule it broke. Ctrl+L jumps to a typed path.
Alt+Left and Alt+Right walk back and forward through the folders you opened.

**Sort and filter the folder view.** Click a column heading to order by name, size, item
count or modified time; clicking the heading already in use turns it around, and the
heading carries a ▲ or ▼ so the order is never a guess. `S` cycles the column and Shift+S
turns it around. `/` opens a filter and the rows narrow as you type, with "4 of 68 names
match" above them; Enter hands the keyboard back to the rows with the filter still on and
Esc clears it. The order stays while you move between folders; the filter does not.

**Pick several rows and move them together.** Ctrl with a click adds or removes a row,
Shift with a click takes everything from the row you were on to the one you clicked, Shift
with Up and Down extends it a row at a time, Ctrl+A picks every row, Esc drops back to one.
The line above the rows says "3 picked, 969.4 KB", and Delete then moves the whole batch
through the same bin and journal in one press pair. One locked file does not abort the
rest: the status line says which moved, which stayed and why.

**A change no longer throws you out of the folder you were in.** After a rename, a new
folder or a delete the app re-read the disk and then showed the root of the drive; it now
comes back to the same folder with the changed row selected, in the view you were using.

## What has actually run

Run on Linux under a virtual display, on a 33,027-file tree (`/usr/lib`, 2.8 GB, walked in
0.25 s) and on small folders made for the purpose: the scan, the map, the folder view,
opening a file, delete to the bin and restore, rename, new folder, go to a path, back and
forward, sorting by every column in both directions, filtering, picking rows with Ctrl and
Shift, Ctrl+A, and a three-file batch moved to the bin in one press pair.

151 tests pass, including the sort and filter rules (every key, both directions, folders
first, the name tie-break that makes two runs agree) and the batch rules (counts, bytes,
the journal, a missing file among the batch, an empty batch, a folder with its contents).

Every screen in this note was driven by real key presses and real clicks in the running
app, and the screenshots in the README come from that app.

**Not run, and said plainly:**
- Nothing has been launched on Windows, including this installer. The Start menu
  shortcut, the Add or Remove Programs entry and the uninstaller are built but unproven.
- The disk-full message is unit-tested by injecting the failure. It has not been seen on
  a real full drive.
- No screen reader has been used. The controls carry accessible names, checked by
  printing them from the running app, but Narrator has not read them.

## Nothing here deletes a file

Delete and cleanup move files into a bin inside the folder, every move is journalled
before it happens, and Restore puts a file back where it came from. The kill test stands:
8 runs killed mid-move, 0 files lost, 3,000 of 3,000 restored byte-identical.
