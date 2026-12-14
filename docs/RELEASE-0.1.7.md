# Platmap 0.1.7 (Windows, installer)

**Install:** download `platmap-setup-0.1.7.exe` and run it. It installs to
`C:\Program Files\Platmap`, adds a Start menu shortcut and a desktop shortcut, and
appears in Add or Remove Programs with its own uninstaller.

**No install:** `platmap-0.1.7-win-x64.zip` is the same build as a folder, and
`platmap-0.1.7-portable.exe` is the whole app in one file.

## What is new since 0.1.6

**Ctrl+Z puts back the last move or rename.** The journal already holds both paths of
every move and rename, so the undo is that record walked backwards and written down like
any other change. It refuses instead of guessing when the file is no longer where the last
change left it, when something now sits where it came from, or when that folder is gone,
and it says which of those it is. Copies are not undone: undoing one would mean deleting
something, and nothing here deletes outside the bin on purpose.

**Ctrl+Shift+C and Ctrl+Shift+M send the picked rows to a folder you type.** Moving a file
into a folder you are not standing in is the common case, and it should not need walking
there first. The box starts on the folder you are in and offers back the last destination
used. It goes through the same transfer code, the same journal and the same refusals as a
paste; a folder that does not exist is one sentence and nothing moves.

**Recent folders in the sidebar.** The last six folders you were in, newest first, each
with its path underneath, and one click goes back there. It is filled from the same trail
Alt+Left and Alt+Right walk, so there is one record of where you have been rather than two
that can disagree, and the folder you are standing in is left out.

The changelog also got its sections back in order: 0.1.5 and 0.1.6 items had drifted into
one list under the wrong heading.

## What has actually run

Run on Linux under a virtual display, driven by real key presses and clicks: a rename
undone with Ctrl+Z, a move undone with Ctrl+Z, a file sent to a typed folder with
Ctrl+Shift+M, and drilling into three folders then clicking one of them in the recent list.

178 tests pass.

**Not run, and said plainly:**
- Nothing has been launched on Windows, including this installer. The Start menu
  shortcut, the Add or Remove Programs entry and the uninstaller are built but unproven.
- The disk-full message is unit-tested by injecting the failure. It has not been seen on
  a real full drive.
- No screen reader has been used.

## Nothing here deletes a file by accident

Delete and cleanup move files into a bin inside the folder, every move is journalled
before it happens, and Restore puts a file back where it came from. Undo is the same
journal walked backwards. Emptying the bin is the one deliberate exception: it names what
it will delete, asks for a second press, and writes a purge line to the same journal for
every item it removes.
