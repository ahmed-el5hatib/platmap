# Platmap 0.1.9 (Windows, installer)

**Install:** download `platmap-setup-0.1.9.exe` (31 MB) and run it. It installs to
`C:\Program Files\Platmap`, adds a Start menu shortcut and a desktop shortcut, and
appears in Add or Remove Programs with its own uninstaller. It carries the .NET runtime
inside it, so nothing else is needed.

**No install:** `platmap-0.1.9-win-x64.zip` (42 MB) is the same build as a folder.

Both are linked from this page and kept in the repository at `dist/v0.1.9` on the
`release-assets-0.1.9` branch, because they are larger than the release attach path used to
build them allows (25 MB).

## If it will not start, run the doctor first

Beside `platmap.exe` there is `platmap-doctor.cmd`. Double-click it. It opens a window, checks
this copy of the app on this machine, and prints what it found:

- the runtime it is running on, and whether that runtime ships in the folder or has to be
  installed separately;
- whether it can write its own folder, its settings and its log;
- which disks it can see, with their free space;
- what it read when it scanned the folder the app would open: how many files, how many folders,
  how much space, and how many folders it could not open;
- a plain sentence for anything that is wrong, and the path of the file those words went into.

That file is `platmap-doctor.txt`, in the same folder as `platmap.exe`. If the window never
appears on your machine, send that file and `platmap.log` from
`%LOCALAPPDATA%\Platmap` and the reason will be in them.

The same check runs from a terminal with `platmap.exe --doctor`, which exits with 1 when
something is wrong, so a script can tell.

If the app stops before it draws its window, it writes `platmap-crash-<date>.txt` beside itself
first: the exception, where it happened, and the same machine facts the doctor prints.

## What you get that 0.1.8 did not have

**Show folder, from the bin.** Every file listed on Cleanup now has a Show folder button next to
Restore. It opens the folder that file came from, so you can see what is left beside it before
deciding whether to put it back. Nothing is restored and the file stays in the bin; the line
reads "Went to ...". If that folder is gone, the button says so in words instead of failing.

**A doctor for the first run on a machine nobody has tried.** Everything described above. It
exists because none of this has been launched on Windows yet, and a machine that refuses to show
a window leaves nothing to look at except a file.

**A build says which build it is.** A build that no release stamped reports its version as
`0.0.0-dev` rather than claiming a number it does not have, so a copy someone sends us can always
be identified from the doctor's report.

## What has actually run

Run on Linux under a virtual display, driven by real clicks and key presses:

- the Show folder button in the bin, clicked on a real bin row: the folder view landed on
  `/tmp/demo17/keep` and the log recorded `cleanup: show folder for /tmp/demo17/keep/gone.bin`;
- the doctor, all the way through: a good machine (report written, exit 0), a folder that is not
  there (a sentence naming it, exit 1), and a state folder it cannot write (a sentence saying so,
  and the report still written in the folder it was given);
- the window still starting normally after both changes.

192 tests pass.

**Not run, and said plainly:**
- Nothing has been launched on Windows, including this installer, the app itself, the doctor and
  `platmap-doctor.cmd`. The Start menu shortcut, the Add or Remove Programs entry and the
  uninstaller are built but unproven. The doctor is the first thing to run there, and it is the
  first thing that will say what is wrong if something is.
- The installer and the folder zip are linked from the repository rather than attached to this
  release: the attach path used here stops at 25 MB, and these are 31 MB and 42 MB.
- The disk-full message is unit-tested by injecting the failure. It has not been seen on a real
  full drive.
- No screen reader has been used.

## Nothing here deletes a file by accident

Delete and cleanup move files into a bin inside the folder, every move is journalled before it
happens, and Restore puts a file back where it came from. Undo is the same journal walked
backwards, and taking back a copy puts the copy in the bin rather than removing it. Emptying the
bin is the one deliberate exception: it names what it will delete, asks for a second press, and
writes a purge line to the same journal for every item it removes.

## Where these files live, and why

The installer and the folder zip are linked from the release page and kept in the repository at
`dist/v0.1.9` on the `release-assets-0.1.9` branch, because they are 31 MB and 42 MB and the
release attach path used while building them stops at 25 MB.

That branch is temporary, like the one for 0.1.8. Delete it once the files are attached to the
release properly, which is one upload from Ahmed's own machine, or once a larger attach path
exists.
