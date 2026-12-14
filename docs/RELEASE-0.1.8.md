# Platmap 0.1.8 (Windows, installer)

**Install:** download `platmap-setup-0.1.8.exe` (31 MB) and run it. It installs to
`C:\Program Files\Platmap`, adds a Start menu shortcut and a desktop shortcut, and
appears in Add or Remove Programs with its own uninstaller. It carries the .NET runtime
inside it, so nothing else is needed.

**No install:** `platmap-0.1.8-win-x64.zip` (42 MB) is the same build as a folder.

Both are linked from this page and kept in the repository at `dist/v0.1.8` on the
`release-assets-0.1.8` branch, because they are larger than the release attach path used to
build them allows (25 MB).

## What you get that 0.1.7 did not have

**A second folder beside the list.** Click a side and the keys act on it, Tab switches
sides, and the side you clicked is outlined. F6 moves the picked rows to the other side and
F7 copies them there; dragging a row onto a folder in either pane moves it, both ways. The
pane has its own filter box for long folders, F2 renames the row its cursor is on,
Ctrl+Shift+N makes a folder in it, Ctrl+L jumps it to a folder you type, Shift with a click
picks the whole range, and Ctrl+C, Ctrl+X and Ctrl+V act on the side you clicked last, so a
copy from one pane lands in the other. The pane's folder is remembered between runs.

**The app's own bin stays out of your folders.** Deleting a file puts it in a `.platmap-bin`
folder, and that folder used to appear as a row, be walked by the scan, and put the file you
had just moved to the bin back into search results. It is now left out of the walk, the map,
the search index, the duplicate finder, the folder list and the second pane. Cleanup still
reads it directly, so Restore works.

**Cleanup shows the bin the deletes actually went to.** Deletes go to the bin at the folder
the app was opened on, but Cleanup used to read the bin for the folder on screen, so standing
in a subfolder showed "The bin is empty" while your file sat in the root's bin. Cleanup now
reads the tree's bin from any folder and names it ("The bin is C:\...\.platmap-bin").

**Ctrl+Z takes back a copy.** It used to walk moves and renames only. A copy is now taken
back by moving the copy into the bin, so the original is untouched and the copy can still be
restored from Cleanup: an undo here still never deletes.

**Search results behave like rows.** Alt+Enter shows the whole row (path, kind, exact bytes,
modified) without opening anything. Ctrl with a click picks one result, Shift picks a range,
Ctrl+A picks every result, and Delete moves the whole set to the bin in one press pair. The
query box used to swallow Delete, Ctrl+A and the arrows for its own text; those keys reach
the results now, and Delete only acts once you have picked a row by hand. The results are
also asked again from the fresh index after a change, so a file you just removed no longer
lingers in the list.

**Empty folders are on the map.** A folder with no bytes had no tile, so it was invisible on
the one screen whose job is showing where things are. Empty folders and zero-byte files now
get a small marker in a strip under the map, and the arrow keys and Enter reach them there.
Nothing changed for anything with bytes: a tile's area is still exactly its share.

## What has actually run

Run on Linux under a virtual display, driven by real key presses and clicks: two panes with
the filter, F2 rename, Ctrl+Shift+N, Ctrl+L, Shift+click range picking and Ctrl+C across
panes; a copy taken back with Ctrl+Z and found again in Cleanup; a file deleted in a subfolder
and shown in Cleanup from that subfolder; a folder listed and searched after a delete, with
the bin folder absent; search results picked with Ctrl+A and deleted as a set; Alt+Enter on a
search result; and the map of a folder with three empty folders and a zero-byte file, with the
arrow keys reaching the markers.

188 tests pass.

**Not run, and said plainly:**
- Nothing has been launched on Windows, including this installer. The Start menu shortcut,
  the Add or Remove Programs entry and the uninstaller are built but unproven.
- The installer and the folder zip are linked from the repository rather than attached to
  this release: the attach path used here stops at 25 MB, and these are 31 MB and 42 MB.
- The disk-full message is unit-tested by injecting the failure. It has not been seen on a
  real full drive.
- No screen reader has been used.

## Nothing here deletes a file by accident

Delete and cleanup move files into a bin inside the folder, every move is journalled before
it happens, and Restore puts a file back where it came from. Undo is the same journal walked
backwards, and taking back a copy puts the copy in the bin rather than removing it. Emptying
the bin is the one deliberate exception: it names what it will delete, asks for a second
press, and writes a purge line to the same journal for every item it removes.

## Where these files live, and why

The installer and the folder zip are linked from the release page and kept in the repository
at `dist/v0.1.8` on the `release-assets-0.1.8` branch, because they are 31 MB and 42 MB and the
release attach path used while building them stops at 25 MB.

That branch is temporary. It exists only for that reason: a note for whoever reads this later,
including a future me. Delete it once the files are attached to the release properly, which is
one upload from Ahmed's own machine, or once a larger attach path exists. Deleting the branch
leaves main untouched; nothing else references it except the links in this release's notes.
