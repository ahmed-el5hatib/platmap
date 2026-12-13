# Platmap 0.1.6 (Windows, installer)

**Install:** download `platmap-setup-0.1.6.exe` and run it. It installs to
`C:\Program Files\Platmap`, adds a Start menu shortcut and a desktop shortcut, and
appears in Add or Remove Programs with its own uninstaller.

**No install:** `platmap-0.1.6-win-x64.zip` is the same build as a folder, and
`platmap-0.1.6-portable.exe` is the whole app in one file.

## What is new since 0.1.5

**Alt+Enter shows what is on the selected row.** One card above the list with the whole
path, what kind of file it is, the exact byte count beside the readable size, and the
modified time to the second. A folder also says how much is inside it at every depth and
how many things sit directly in it.

**Empty the bin.** Files moved to the bin were never actually deleted, so the space never
came back and the bin grew forever. The Cleanup screen now opens with what is in the bin
and how much space it holds, and one button that empties it. It is the only thing in the
app that deletes for good, so it names the count and the size, turns red, and waits for a
second press. Restore stays beside each file.

**Folders first, and the keys a list is expected to answer.** F keeps folders above files
whatever the column is sorted by, and is remembered between runs. F5 reads the folder again
and says how many rows came back. Home and End jump to the ends, PageUp and PageDown move
fifteen rows, and each of them moves the pick with the cursor.

## What has actually run

Run on Linux under a virtual display, driven by real key presses and clicks: `/usr/lib`
(83 entries, 2.8 GB), copy and paste between folders, the empty-folder flow, the details
card on a folder and on a file, folders-first and the list keys, and emptying a bin with
two files in it.

171 tests pass.

**Not run, and said plainly:**
- Nothing has been launched on Windows, including this installer. The Start menu
  shortcut, the Add or Remove Programs entry and the uninstaller are built but unproven.
- The disk-full message is unit-tested by injecting the failure. It has not been seen on
  a real full drive.
- No screen reader has been used.

## Nothing here deletes a file by accident

Delete and cleanup move files into a bin inside the folder, every move is journalled
before it happens, and Restore puts a file back where it came from. Emptying the bin is the
one deliberate exception: it names what it will delete, asks for a second press, and writes
a purge line to the same journal for every item it removes.
