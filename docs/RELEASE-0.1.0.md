# Platmap 0.1.0 (Windows, first downloadable build)

Unzip `platmap-win-x64.zip` anywhere and double click `platmap.exe`. A console
window opens, reads the drive you point it at, and opens the interface in your
browser at a local address. Close the console window to stop it.

```
platmap.exe                  reads C:\ by default
platmap.exe D:\              reads another drive
platmap.exe D:\Projects      reads one folder
```

Nothing is installed and nothing needs the .NET runtime: the build is
self-contained.

## What is in it

- **Storage map.** Every tile's area is the bytes it stands for. Click to select,
  double click to drill in, Backspace to go up.
- **Folder view.** The same folder as a sortable list: size, share of the folder,
  item count, modified time.
- **Duplicates.** Size groups, then a 64 KB head hash, then a full hash. A group
  matched only on a prefix is labelled that way and can never be cleaned.
- **Cleanup, bin and restore.** Review what could go, see which copy is kept and
  which one moves, arm the button and confirm, then find the files in the bin with
  Restore on each. Files move into `.platmap-bin` inside the scanned folder.

## What has been run, and where

**On Windows: nothing yet.** This is the first Windows build and it has not been
launched on Windows at all. It is compiled for Windows from the same code that was
run on Linux, and the interface is the same interface that was screenshotted on
Linux. Treat the first launch as the test it is.

**On Linux, run and measured:**

- The scanner: 132,828 files, 6,605,160,495 bytes, 0.4 s, about 325,000 files/s.
- The map: 8 tiles filling exactly 600,000 units, zero overlapping pairs, worst
  area error 2e-16.
- Duplicates on that tree: 1,327 groups, 674.5 MB recoverable, 33,651 files hashed.
- Cleanup end to end: plan, move to the bin, restore, and a tampered file refused
  with the reason recorded.
- The journal under kill: 8 runs of 3,000 files each, SIGKILL mid-loop, zero files
  lost, zero open intents after recovery, 3,000 of 3,000 restored byte-identical.
- 66 unit tests.

**Not proven anywhere yet:** the Windows junction refusal (the test exists and
runs when the suite is run on Windows), Windows path behaviour in general, and how
fast a real NTFS drive scans.

## What this build is not

- It is not WinUI 3. The interface is HTML in your browser, served from a local
  address by the same process that does the scanning. The WinUI 3 shell is the next
  piece of work; this build exists so there is something to download and use now.
- There is no installer, and the executable is not signed, so Windows will warn the
  first time and your antivirus may look at it.
- Nothing in it can delete a file. Cleanup only moves files into the bin.

## If something goes wrong

Close the console window. The scanned folder keeps a `.platmap-bin` directory with
the journal and anything you moved; delete it only after you have restored what you
want back.
