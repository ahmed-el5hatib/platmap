# Platmap 0.1.10 (Windows, installer)

**Install:** download `platmap-setup-0.1.10.exe` (31 MB) and run it. It installs to
`C:\Program Files\Platmap`, adds a Start menu shortcut and a desktop shortcut, and
appears in Add or Remove Programs with its own uninstaller. It carries the .NET runtime
inside it, so nothing else is needed.

**No install:** `platmap-0.1.10-win-x64.zip` (42 MB) is the same build as a folder.

Both are linked from this page and kept in the repository at `dist/v0.1.10` on the
`release-assets-0.1.10` branch, because they are larger than the release attach path used to
build them allows (25 MB).

## This release exists because the first Windows run showed an empty window

The window opened, and nothing was in it. The app had opened on the root of the drive and was
walking all of it before drawing anything, which on a real machine takes minutes. Nothing was
broken and nothing was blocked: it was silent while it worked, and a silent window cannot be told
apart from a dead one.

**The window now says what it is doing from the first frame.** It shows the path it is reading,
how many files and folders it has found so far, the folder it is in now, and two ways out:
**Stop reading**, and **Read another folder**. Stopping keeps what was read and says so: "Stopped
reading / after 178,533 files. What was read so far is on screen."

**It opens on your own folder, not the root of a drive.** A drive root is the slowest thing there
is to read and the least useful thing to show first. With no folder given, the app opens on the
person's own folder, so files are on screen at once.

**The doctor's report now appears where it lands.** Installed under Program Files, a standard user
cannot write beside the app, so the report goes to `%LOCALAPPDATA%\Platmap`; `platmap-doctor.cmd`
used to print a pointer to it and now prints the report itself, from whichever of the three places
it was written.

## These downloads are not signed

There is no code-signing certificate behind this project, so Windows will say so: "Windows
protected your PC" the first time either file runs, and "Unknown publisher" if it asks for
permission. To get past it, on the downloaded file: right-click, **Properties**, tick **Unblock**
at the bottom, OK. Then run it and press **More info**, then **Run anyway**. Do that for the
installer, and again for `platmap.exe` if Windows asks a second time. This is not what went wrong
in 0.1.9: the window did open there.

## If it will not start, run the doctor first

Beside `platmap.exe` there is `platmap-doctor.cmd`. Double-click it. It checks this copy of the
app on this machine and prints what it found: the runtime it is running on and whether that
runtime ships in the folder, whether it can write its own folder, its settings and its log, which
disks it can see, what it read when it scanned, and a plain sentence for anything that is wrong.
It writes the same words to `platmap-doctor.txt` and prints that file. If the window never appears,
send that file and `platmap.log` from `%LOCALAPPDATA%\Platmap`.

## What has actually run

Run on Linux under a virtual display, driven by real clicks:

- the reading panel on a first walk of `/`: "150,639 files in 25,207 folders so far", the folder it
  was in, and both buttons;
- Stop reading clicked on that panel: "Stopped reading / after 178,533 files. What was read so far
  is on screen.", with the partial map drawn;
- no folder given: the app opened on the person's own folder and read 9,374 files in 0.08 s;
- the window starting normally, with the Cleanup and doctor work from 0.1.9 still in place.

194 tests pass.

**Not run, and said plainly:**
- Nothing has been launched on Windows, including this installer, the app, the doctor and
  `platmap-doctor.cmd`. The reading panel is the fix for what Windows showed, and it has been seen
  working only on Linux.
- The installer and the folder zip are linked from the repository rather than attached: the attach
  path used here stops at 25 MB, and these are 31 MB and 42 MB.
- The disk-full message is unit-tested by injecting the failure. It has not been seen on a real
  full drive.
- No screen reader has been used.

## Nothing here deletes a file by accident

Delete and cleanup move files into a bin inside the folder, every move is journalled before it
happens, and Restore puts a file back where it came from. Undo is the same journal walked
backwards. Emptying the bin is the one deliberate exception: it names what it will delete, asks
for a second press, and writes a purge line to the same journal for every item it removes.

## Where these files live, and why

The installer and the folder zip are linked from the release page and kept in the repository at
`dist/v0.1.10` on the `release-assets-0.1.10` branch, because they are 31 MB and 42 MB and the
release attach path used while building them stops at 25 MB. That branch is temporary, like the
ones for 0.1.8 and 0.1.9.
