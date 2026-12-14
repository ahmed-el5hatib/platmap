# Platmap

A file manager that draws your disk before it lists it. The storage map is nested
rectangles where a tile's area is exactly the bytes it stands for, so the answer to
"where did my space go" is the picture, not a number you have to trust. A folder with no bytes in
it has no area to draw, so empty folders and zero-byte files get a small marker in a strip under
the map, where the arrows and Enter reach them like any other tile.

Windows is the target. The core is C# on .NET 8 and the interface is its own native
window (Avalonia): no browser, no local server, no localhost address.

**[Download the Windows installer](https://github.com/ahmed-el5hatib/platmap/releases/tag/v0.1.9)**:
run `platmap-setup-0.1.9.exe`. It installs to Program Files, adds a Start menu
shortcut, and uninstalls cleanly, and it carries the .NET runtime inside it, so nothing
else is needed. There is also a folder zip. Both are linked from the release page and kept
in the repository at `dist/v0.1.9` on the `release-assets-0.1.9` branch, because they are
31 MB and 42 MB and the release attach path used to build them stops at 25 MB. It has not
been launched on Windows yet, and neither has the installer, so if it will not start, run
`platmap-doctor.cmd` beside it: [when it will not start](#when-it-will-not-start) says what
it prints and which file to send.

**These files are not signed, and Windows will say so.** There is no code-signing certificate
behind this project, so Windows shows "Windows protected your PC" the first time either file is
run, and "Unknown publisher" if it asks for permission. To get past it: on the downloaded file,
right-click, Properties, tick **Unblock** at the bottom, OK; then run it and press **More info**,
then **Run anyway**. Do that for the installer, and again for `platmap.exe` if Windows asks a
second time.
[What has run where](docs/RELEASE-0.1.9.md).

**Nothing here deletes a file.** Cleanup moves files into a bin inside the folder, every
move is journalled before it happens, and Restore puts a file back where it came from. That bin
is the app's own folder, `.platmap-bin`, so the folder list, the second pane, the map, the search
index and the duplicate finder all leave it out: a file you moved to the bin does not come back
in search, and it shows up only where it belongs, on the Cleanup screen. Each file there
carries Show folder beside Restore, which opens the folder it came from without putting
anything back.

![Reading the first folder](docs/screenshots/reading-first-walk-light.png)

*The first walk of a folder says what it is doing from the first frame: the path it is reading,
how many files and folders it has found so far, the folder it is in now, and two ways out, Stop
reading or Read another folder. A window that says nothing while it walks a whole drive cannot be
told apart from one that has crashed. With no folder given the app opens on your own folder
rather than the root of a drive, so there is usually something on screen at once.*

![Taking back a copy puts it in the bin](docs/screenshots/undo-copy-to-bin-light.png)

*Ctrl+Z after a copy: the copy is taken back by putting it in the bin, so the line reads "Took
the copy back: a.txt is in the bin. Restore it from Cleanup. Nothing was deleted." and Cleanup
lists /tmp/demo12/dest/a.txt with its Restore button. The folder it was copied into is empty
again and the original was never touched.*

![A file moved to the bin does not come back in search](docs/screenshots/bin-not-in-search-light.png)

*After "Moved big.bin to the bin", searching `big` answers "0 matches": the bin is the app's own
folder, so the index, the list and the map leave it out, and Cleanup still lists the file with
its Restore button.*

![Showing where a binned file came from](docs/screenshots/cleanup-show-folder-light.png)

*Every file in the bin has Show folder beside Restore. One click on `/tmp/demo17/keep/gone.bin`
opens the folder view on `/tmp/demo17/keep` with the line "Went to /tmp/demo17/keep.", so you
can see what is left next to it before deciding to put it back. Nothing is restored and the
file stays in the bin.*

![Picking several search results](docs/screenshots/search-pick-several-light.png)

*Ctrl+A in the results: five matches picked, the line says "5 picked · 146.5 KB · Delete moves them
all to the bin in one press pair", and two presses of Delete moved all five with the line "Moved 5
items (146.5 KB) to the bin. Restore them from Cleanup. Nothing was deleted."*

![The whole row from a search result](docs/screenshots/search-details-light.png)

*Alt+Enter on a search result: path, kind, the exact byte count and the modified time, above the
results, without opening the file. The same key does the same thing in the folder view.*

![Search over the whole drive](docs/screenshots/search-light.png)

*Search over 132,828 files: "font" answered in 7.7 ms, each row saying why it matched.*

![Empty folders on the map](docs/screenshots/map-empty-folders-light.png)

*/tmp/demo16 has two folders with bytes and three empty ones plus a zero-byte file. The two with
bytes keep their share of the area exactly; the four with nothing in them are the small markers
under the map, and the third press of the right arrow ringed the third of them.*

![The storage map of /usr](docs/screenshots/map-light.png)

*/usr: 132,828 files, 6.2 GB, scanned in 0.4 s. Every tile is proportional to its folder.*

## What works today

| Piece | State |
| --- | --- |
| Read-only scanner | working, 132,828 files in 0.4 s on a Linux tree, ~325,000 files/s |
| Treemap layout | working, area equals bytes, checked numerically; empty folders and zero-byte files have no bytes to draw, so they are drawn as markers under the map and the keys reach them there |
| Folder view | working, drill-in, Alt+Enter shows the selected row in full (path, kind, exact bytes, modified), every entry in the folder read from disk so nothing is hidden by the scan (the app's own `.platmap-bin` excepted, since it is the app's bookkeeping and not yours), empty folders listed rather than dropped, every column carrying its own gap, Enter or a double click opens a file with its own program, Delete moves it to the bin after a confirming second press, F2 renames, click a column heading to sort by name, size, item count or modified time, `/` narrows the rows to the names that contain what you type, and Ctrl or Shift with a click picks several rows to move to the bin in one batch |
| Copy, cut and paste | working: Ctrl+C holds the picked rows, Ctrl+X holds them to move, Ctrl+V puts them into the folder on screen; a name that is already there stops it instead of overwriting, a folder copies with everything inside it, and every copy and move goes into the same journal as a delete; Ctrl+Z takes back the last move, rename or copy, read out of that journal: a move goes back where it came from, and a copy is put in the bin so it can still be restored, because an undo never deletes anything; Ctrl+Shift+C and Ctrl+Shift+M send the picked rows to a folder you type, so a move does not need a walk to the destination first; with two panes open all three keys act on the side you clicked last, so Ctrl+C in one pane and Ctrl+V in the other copies across without reaching for F7, and a sentence about picked folders no longer claims they are 0 B |
| Go to a path | working: Ctrl+L opens a one-line box with the current folder in it, Enter jumps there; a path outside the folder being read becomes the new folder, a path to a file opens its folder with that file selected, and a path that does not exist says so and changes nothing |
| Rename and new folder | working: F2 renames the selected row or search result and leaves the extension out of the selection, Ctrl+Shift+N makes a folder in the folder you are in, both are written to the journal before anything is touched, and a refused name says which rule it broke (empty, a separator, a name Windows keeps for a device) |
| Duplicate finder | working, 1,327 groups and 674.5 MB found on /usr |
| Search | working in the window: 132,828 files indexed, a selective word answered in 3-8 ms (about 60 ms for a word that matches most of the drive), each row saying why it matched; Enter opens the file, Shift+Enter shows it in its folder, Alt+Enter shows the whole row (path, kind, exact bytes, modified) without opening anything, Ctrl or Shift with a click picks several results (Ctrl+A picks them all) and Delete then moves the whole set to the bin in one press pair, and the results are asked again from the fresh index after anything changes, so a file you just removed does not linger in the list |
| Saved index and map | working: the walk and the index are written to disk and loaded on the next start, so the map is drawn and search answers before the disk has been read again |
| Keyboard | working across search, the map and the folder view, the map answers the arrows, Enter and Delete the same way the list does (Enter goes into a folder tile or opens a file tile with its own program, Delete asks and then moves the tile to the bin inside the folder): arrows move a selection, Shift with the arrows extends it, Ctrl+A picks every row, Esc drops back to one, Ctrl+C, Ctrl+X and Ctrl+V copy, cut and paste on the side you clicked last, Enter goes in, Backspace comes out, Ctrl+F jumps to search, F2 renames, Ctrl+Shift+N makes a folder, Ctrl+L jumps to a typed path, Alt+Left and Alt+Right walk back and forward through the folders you opened, S changes the sort column and Shift+S turns it around, F keeps folders above files and remembers it, F5 reads the folder again, Home and End jump to the ends and PageUp and PageDown move a screen at a time, `/` filters the folder by name and Esc clears it |
| Two panes | working: a second folder beside the list, with its own rows and its own sort; click a side to make it the one the keys act on, Tab switches, F6 moves the picked rows to the other side and F7 copies them there, dragging a row onto a folder row in either pane moves it, both ways, the second pane has its own filter box for long folders, F2 renames the row its cursor is on, Ctrl+Shift+N makes a folder in it, Ctrl+L jumps that pane to a folder you type (remembered between runs, like the pane itself), a click anywhere in the pane, not only on a row, gives it the keys, Shift with a click picks the whole range from the row the cursor was on, Ctrl with a click picks one at a time, and the second folder is remembered between runs |
| Recent folders | working: the sidebar lists the last six folders you were in, newest first, and one click goes back there; it is the same trail Alt+Left walks |
| Settings screen | working: start folder, folders never proposed for cleanup, folders left out of scans, result count, log level, saved to `settings.json` |
| Log you can send | working: `platmap.log` next to the settings, rotating at 2 MB, one line per event |
| First run and error states | working: a first-run note, a card naming any folder that could not be read, a clear state for a folder that does not exist or refuses changes, and a cleanup view that says so instead of failing when the bin cannot be created |
| Long paths | declared `longPathAware`, so Windows paths past 260 characters are read rather than refused |
| Accessible names | working: every tile, folder row and search result carries a name a screen reader can read; checked by printing them, not by a screen reader |
| Suggestion engine | working, read-only, rolls up to a few lines |
| Journal and bin | built and tested |
| Cleanup screen | working: plan, confirm, move to the bin, restore, a refusal that says why in words, and Empty the bin - the one thing here that deletes for good - which shows how many items and how much space and asks for a second press; it always shows the bin for the folder the app was opened on, so a file deleted in a subfolder is there with its Restore button, and the card names that bin folder; each file in the bin carries Show folder beside Restore, which opens the folder it came from without putting anything back, and says so in words when that folder is gone |
| First walk | working: the window says which path it is reading, how many files and folders it has found so far and where it is now, with Stop reading and Read another folder on offer from the first frame; with no folder given it opens on the person's own folder, not the root of a drive |
| Doctor | working: a copy of the app that says what it needs on a machine without opening a window - the runtime it is running on, whether it can write its own folder, settings and log, which disks it can see, and what it read when it scanned the folder the app would open - then says in words what is wrong, if anything is, and names the file it wrote; run it with `--doctor` or with `platmap-doctor.cmd`, which ships beside `platmap.exe`; run on Linux, not yet on Windows |
| Dark theme | not in the app yet; the dark screenshots below are the prototype |
| Explorer integration, clipboard watching | not built, not planned for this version |

### Launch, measured

The walk and the index are saved between runs. On the next start the map is drawn from
the saved walk while the disk is read again in the background. On a 132,828-file tree,
one core: process start 19:33:45.389, saved map on screen 19:33:45.950, fresh walk done
19:33:46.712; the saved index loads in 194 ms. On a drive with millions of files that
gap is the whole walk.

![The first-run note and an unreadable folder](docs/screenshots/first-run-light.png)

*First run: what the app does, that nothing is deleted, and the folder the walk was
refused, named rather than counted.*

![The settings screen](docs/screenshots/settings-light.png)

*Settings: the file it is using, the start folder, the result count, the log level,
protected and excluded folders, and a Save that says when it saved.*

![The folder view](docs/screenshots/folder-view-light.png)

*The same data as a list: size, share of the folder, item count, modified time.*

![Sorting and filtering the folder view](docs/screenshots/sort-and-filter-light.png)

*/usr/lib sorted by name and filtered to `python`: the heading says which column is in use
and which way it runs, and the line above it says how many names matched.*

![Picking several rows](docs/screenshots/multi-select-light.png)

*/usr/lib with three folders picked: Ctrl or Shift with a click picks several, the line above
says how many and how big, and Delete moves the whole batch to the bin in one press pair.*

![The whole of a folder, not only its biggest files](docs/screenshots/full-listing-light.png)

*/usr/lib: all 83 entries, folders and files, empty ones included. The list is read from
the folder itself when you open it, so nothing is missing because of how the scan stores
things.*

![Picking a range in the second pane](docs/screenshots/second-pane-range-pick-light.png)

*Shift with a click in the second pane: four rows picked from the row the cursor was on, and the
pane's own title says "6 items · 11.7 KB · 4 picked". Ctrl with a click picks one at a time, and
F6 or F7 then carries the whole range to the other side.*

![Copying from the second pane into the list](docs/screenshots/copy-from-second-pane-light.png)

*Ctrl+C on notes.txt in the second pane, Tab, Ctrl+V: the file is copied into /tmp/demo9/src,
the line reads "Copied 1 item (48.8 KB) into src.", and the same copy is in the journal, so
Ctrl+Z takes it back.*

![Jumping the second pane to a typed folder](docs/screenshots/second-pane-go-to-light.png)

*Ctrl+L with the second pane active: typed /tmp/demo10, the pane went there and the line
reads "Other pane: /tmp/demo10." The folder is remembered, so the next run opens on it.*

![Making a folder in the second pane](docs/screenshots/second-pane-new-folder-light.png)

*Ctrl+Shift+N with the second pane active: `inbox2` is made in /tmp/demo9, the line reads
"Made the folder inbox2.", and the pane lists it at once.*

![Opening a file from the map](docs/screenshots/map-open-light.png)

*Enter on a file tile opens it with its own program: the line reads "Opened a.bin" and the
tile stays selected. Moving the selection redraws the tiles in place rather than rebuilding
the view.*

![Delete on the map](docs/screenshots/map-delete-light.png)

*Delete on the map: the selected tile is a file, the first press asks, the second moves it to
the bin inside the folder. The line reads "Moved big.bin to the bin. Restore it from Cleanup.
Nothing was deleted." and the map redraws without it.*

![Renaming in the second pane](docs/screenshots/second-pane-rename-light.png)

*F2 on the row the second pane's cursor is on: `park` became `park3`, the line reads
"Renamed park to park3.", and the journal has it, so the same rename can be seen in Cleanup.*

![Filtering the second pane](docs/screenshots/second-pane-filter-light.png)

*The second pane has its own filter: "su" leaves `sub` out of the two folders there, and the
line under the path says "1 items · 1 of 2 match".*

![Dragging a folder from the other pane back into the list](docs/screenshots/drag-back-light.png)

*The other direction: `dest` dragged out of the second pane onto `reports` in the list. The
line reads "Moved 1 item (507.8 KB) into reports.", `reports` grew, and the second pane is
down to two folders.*

![Dragging a row into the other pane](docs/screenshots/drag-between-panes-light.png)

*A row dragged from the list onto a folder row in the other pane moves there: `b.bin` went
into `dest`, the line under the title says "Moved 1 item (117.2 KB) into dest.", and the
other pane's item count went up.*

![Two panes side by side](docs/screenshots/two-panes-light.png)

*Two panes: the folder on the left is where the rows are picked, the folder on the right is
where they go. F6 moved `sub` across; the line under the title says so, and the other pane
lists it straight away.*

![Recent folders in the sidebar](docs/screenshots/recent-light.png)

*RECENT is the trail Alt+Left walks, newest first, with the path under each name. Clicking
one goes there and the list follows you.*

![Putting the last move back](docs/screenshots/undo-light.png)

*Ctrl+Z: the journal already holds both paths of every move and rename, so putting the last
one back is the same record walked backwards. It refuses when something now sits where the
file came from, and says which folder is gone rather than guessing.*

![The details of the selected row](docs/screenshots/details-light.png)

*Alt+Enter on a row: the whole path, what kind of file it is, the exact byte count and when
it last changed. A folder also says how much is inside it at every depth and how many things
sit directly in it.*

![Sending a file to a folder you type](docs/screenshots/transfer-to-light.png)

*Ctrl+Shift+M with a row picked: the line says what will move and how big it is, and the
box starts on the folder you are in. Type the destination and press Enter; the same journal
and the same refusals as a paste.*

![Copying a file into another folder](docs/screenshots/copy-paste-light.png)

*Ctrl+C on a row, open the folder you want it in, Ctrl+V: the line above says what landed
there and how big it is. A name that is already taken stops it; nothing is overwritten.*

![Renaming from the folder view](docs/screenshots/rename-light.png)

*F2 on a row: the name is offered back with the extension left out of the selection, so
typing replaces the stem and keeps the `.tsx`. Enter saves, Esc changes nothing.*

![Emptying the bin](docs/screenshots/empty-bin-light.png)

*The bin says what is in it and how big it is. Emptying it is the only thing in the app
that deletes for good, so it names the count and the size and waits for a second press;
Restore sits beside it for each file.*

![Duplicates](docs/screenshots/duplicates-light.png)

*Duplicates: 132,066 files walked, 33,651 hashed, 674.5 MB recoverable in 4.3 s.*

![The cleanup screen](docs/screenshots/cleanup-before.png)

*Cleanup: two extra copies, 57,500,000 bytes, each row naming the copy that is kept and
the one that moves. The button arms itself and then confirms, inline.*

![After the move](docs/screenshots/cleanup-after.png)

*After: nothing left to propose, and the two files sitting in the bin with Restore on each.*

The folder view, duplicates and cleanup pictures above are from `prototype/`; the rest
are the app as it runs today.

Dark is the option, light is the default:

![The folder view in dark](docs/screenshots/folder-view-dark.png)

## The rules it is built to

- **Area is size.** A rectangle's area is its bytes, exactly, and a test asserts it
  numerically over sets of 1 to 300 items rather than by eye.
- **Nothing is deleted on the app's word.** Every cleanup proposal carries its
  evidence, its risk, and a sentence about what goes wrong if the call was wrong.
- **A move is a rename.** The bin lives inside the scanned root, so a file is never
  in two places and never in none. Cross-drive moves are refused.
- **Every change is written down first.** A rename, a new folder and a move to the bin
  all put their intent on disk before the file system is touched, so a run that is
  killed halfway can be read back and told honestly instead of guessed at.
- **The journal comes first.** An intent is flushed to disk before a file is touched,
  and a run killed in between is recovered on the next start.
- **A prefix match is never a duplicate.** Groups matched on the first 64 KB are
  labelled that way and cannot be cleaned.
- **Re-check at the move.** Size, modified time and a fresh full hash are compared at
  the moment of the move; anything that changed is refused and left alone.
- **Links are not paths.** Every component of a path is checked for reparse points, so
  a junction cannot turn a duplicate pair into a self-delete.

## Sizes

One formatter for the whole app: binary steps, 1 MB = 1,024 × 1,024 bytes, the same
arithmetic Windows Explorer uses, one decimal place. It is stated in the app's status
bar and pinned by a test.

## When it will not start

A copy of the app can say what it sees on a machine without opening a window:

```
platmap.exe --doctor
```

or run `platmap-doctor.cmd`, which sits beside `platmap.exe` and does the same thing with the
report printed in the window it leaves open. It names the runtime it is running on, whether it can
write its own folder, its settings and its log, the disks it can see, and what it read when it
scanned the folder the app would open. Then it says in words what is wrong, if anything is, and
names the file it wrote: `platmap-doctor.txt`, next to the app. If the window never appears on a
machine, that file and the app's log are what to send.

The doctor runs inside the app, so it needs a runtime to start. The self-contained downloads carry
one; if a copy does not, `platmap-doctor.cmd` says so before it tries, in words, and names the
download that does.

If the app stops before the window appears, it writes `platmap-crash-<date>.txt` beside itself
first: the exception, where it happened, and the same machine facts the doctor prints.

![The doctor's report](docs/screenshots/doctor-report.png)

*Run on Linux against /tmp/demo17: the runtime it found, the three things it can write, the two
disks, one file read in two folders, "nothing: this build has everything it needs to start", and
the path of the file those words went into.*

## Build and run

Requires the .NET 8 SDK.

```bash
# the core and its tests
dotnet test csharp/Platmap.Core.Tests/Platmap.Core.Tests.csproj

# the safety path as a command line, which is what the interface calls
dotnet run -c Release --project csharp/Platmap.Cli -- plan  /path/to/folder /tmp/plan.json
dotnet run -c Release --project csharp/Platmap.Cli -- apply /path/to/folder /tmp/plan.json
dotnet run -c Release --project csharp/Platmap.Cli -- bin   /path/to/folder

# a check of the core against a real tree: walk, layout, duplicates, proposals
dotnet run -c Release --project csharp/CoreCheck -- /usr

# measure a drive: files, seconds, slowest folders
dotnet run -c Release --project csharp/Platmap.Measure -- C:\ --out measure.json
```

The interface prototype is Python 3 and needs nothing else:

```bash
cd prototype
python3 server.py / --port 8765
# then open http://127.0.0.1:8765
```

`prototype/` is the reference for what each screen looks like. It is read-only: it
opens folders, reads sizes, hashes files, and has no write call in it.

## Tests

111 unit tests plus a harness that kills the process on purpose.

```
csharp/Platmap.Core.Tests/   111 tests: layout, walker, duplicates, suggestions, journal, bin, cleanup gate, index, saved tree, settings, log, failure wording
csharp/CrashHarness/         moves 3,000 real files so the run can be killed mid-move
```

The kill test: 8 runs, `SIGKILL` at a random moment between 0.15 s and 1.2 s, every
one killed mid-loop. Zero files lost, zero open intents after recovery, 3,000 of 3,000
restored byte-identical. Each run also caught the single operation in flight and
reported it as "the move never happened" rather than guessing.

## Where it is going

The window exists and the read path is finished; what is left is the parts that need a
decision rather than more code: making the background refresh cheaper without showing a
stale size (measured and rejected once, see
[docs/METHODOLOGY.md](docs/METHODOLOGY.md)), Explorer integration, and anything the
first person to run it on Windows reports. The method is written down in the same file:
vertical slices that end in something runnable, measured rather than estimated, with a
README that is kept current in the same push as the change.

## License

MIT — see [LICENSE](LICENSE).
