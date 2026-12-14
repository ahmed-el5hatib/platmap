# Changelog

All notable changes to this project are recorded here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project uses
[semantic versioning](https://semver.org/spec/v2.0.0.html).

## [0.1.10] - 2026-12-14

### Fixed

- **A window that said nothing while it read a whole drive.** Opening on `C:\` and walking all of
  it left the window blank for minutes, which cannot be told apart from a crash: this is what the
  first run on Windows actually looked like. The window now says what it is doing from the first
  frame: the path being read, how many files and folders it has found so far, the folder it is in
  now, and two ways out, Stop reading and Read another folder. Stopping keeps what was read and
  says so: "Stopped reading / after 178,533 files. What was read so far is on screen."

- **The doctor's report now appears where it lands.** Installed under Program Files a standard
  user cannot write beside the app, so the report goes to `%LOCALAPPDATA%\Platmap`, and
  `platmap-doctor.cmd` used to print a pointer to it instead of the report. It now prints the
  report from whichever of the three places it was written, and says plainly when none of them
  has one.

### Changed

- **The app opens on your own folder, not the root of a drive.** A drive root is the slowest thing
  there is to read and the least useful thing to show first. With no folder given it opens on the
  person's own folder, so files are on screen at once: on Linux it read 9,374 files in 0.08 s.

### Added

- A plain note in the README and on the release page that the downloads are unsigned, with the
  two clicks that get past the Windows warning (Properties, Unblock; then More info, Run anyway).

## [0.1.9] - 2026-12-14

### Added

- **A doctor for the first run on a machine nobody has tried.** `platmap.exe --doctor`, or
  `platmap-doctor.cmd` beside it, checks what the app needs and writes what it found to
  `platmap-doctor.txt` next to the app: the runtime it is running on and whether it is
  self-contained, whether it can write its own folder, its settings and its log, which disks it can
  see, what it read when it scanned the folder the app would open, and a plain sentence for
  anything that is wrong. It exits with 1 when something is wrong, so a script can tell. A crash
  before the window appears now writes `platmap-crash-<date>.txt` with the exception and the same
  machine facts, and a build that no release stamped reports its version as `0.0.0-dev` instead of
  claiming a number. Run on Linux: report written, exit code 1 for a folder that is not there and
  for a state folder it cannot write; not yet run on Windows.

- **Show folder, from the bin.** Every file listed on Cleanup now has a Show folder button next
  to Restore: it opens the folder that file came from, so you can see what is left next to it
  before deciding whether to put it back. Nothing is restored and the file stays in the bin. The
  line reads "Went to /tmp/demo17/keep." and the log records "cleanup: show folder for
  /tmp/demo17/keep/gone.bin". If that folder is gone, the button says so in words instead of
  failing. Clicked for real in the running app on Linux, with gone.bin sitting in the bin of
  /tmp/demo17; not yet run on Windows.

## [0.1.8] - 2026-12-14

### Changed

- **The 0.1.8 downloads are linked from the repository, not attached to the release.** The
  installer (31 MB) and the folder zip (42 MB) carry the .NET runtime inside them, like 0.1.7,
  and are kept at `dist/v0.1.8` on the `release-assets-0.1.8` branch: the release attach path
  used to build them stops at 25 MB. The release page links both and its Assets list is empty on
  purpose, so nobody downloads a build that asks for a runtime it does not have.

### Added

- **Empty folders are on the map.** A folder with no bytes had no tile, so it was invisible and
  the arrow keys could not reach it: the map drew only what had bytes. Every child with no bytes
  (an empty folder, or a zero-byte file) now gets a small marker in a strip under the map, with
  the keys and Enter reaching it exactly like a tile, and the strip sizes itself so all of them
  fit. The area rule is untouched for everything that has bytes. Proven in the running app on
  Linux on /tmp/demo16 (two folders with bytes, three empty folders, one zero-byte file): the two
  kept their share of the area and four markers drew under the map, with the right arrow ringing
  the third of them.

- **Search results can be picked like rows.** Ctrl with a click picks one at a time, Shift with a
  click picks a range, Ctrl+A picks every result, and Delete then moves the whole set to the bin in
  one press pair. The keys the query box used to swallow (Delete, Ctrl+A, the arrows, Alt+Enter)
  now reach the results first; Delete only acts once a row has been picked by hand, so fixing a
  typo in the search never arms a delete. Proven in the running app on Linux: searched "report"
  over /tmp/demo15, pressed Ctrl+A ("5 picked · 146.5 KB · Delete moves them all to the bin in one
  press pair"), pressed Delete twice, and the log reads `batch to the bin: 5 of 5 items, 150000
  bytes` with the folder left holding only other.bin.

- **Ctrl+Z takes back a copy.** The undo only walked moves and renames, so a copy could not be
  taken back at all. It now looks at the newest change the journal holds, and a copy is taken
  back by moving the copy into the bin: the original is untouched, and what goes to the bin can
  be restored from Cleanup, so an undo still never deletes. A copy that is no longer where it was
  left is one sentence and nothing moves. Proven in the running app on Linux: copied a.txt into
  /tmp/demo12/dest, pressed Ctrl+Z, the line read "Took the copy back: a.txt is in the bin.
  Restore it from Cleanup. Nothing was deleted.", the log reads the same, dest was empty again,
  the original a.txt was still in place, and Cleanup listed /tmp/demo12/dest/a.txt with its
  Restore button. Three new tests cover it; 185 tests pass.

- **Copy across the panes with the plain keys.** Proven in the running app on Linux: clicked
  the second pane (it took the keys, blue border), pressed Down twice to pick `notes.txt`,
  Ctrl+C, then Tab and Ctrl+V. The line read "Copied 1 item (48.8 KB) into src." and the log
  line reads `copy: 1 of 1 items into /tmp/demo9/src, 50000 bytes`. The other way round, a row
  picked in the list and pasted with the pane holding the keys logged
  `copy: 1 of 1 items into /tmp/demo10, 406 bytes`.

- **Ctrl+L jumps the second pane to a folder you type.** The list has had a typed jump since
  0.1.4; the second pane only had walking. A path to a file opens its folder, a path that is
  not there is one sentence and the pane does not move, and the folder it lands on is
  remembered like the pane itself. Proven in the running app on Linux: with the second pane
  active, Ctrl+L, `/tmp/demo10`, Enter, and the line reads "Other pane: /tmp/demo10." with
  that folder listed and `splitFolder` saved as `/tmp/demo10`.

- **Enter opens a file from the map, and the arrows answer every press.** Enter on a file
  tile hands it to its own program, the way the list does; on a folder tile it still goes in.
  A selection change now redraws the canvas in place instead of rebuilding the whole view,
  which is less work per keypress and leaves the tiles in place while the selection moves.
  Proven in the running app on Linux: Down, Enter into /tmp/demo9/src, two Downs landing on
  `a.bin`, and Enter gave "Opened a.bin" on the line and `opened /tmp/demo9/src/a.bin` in the
  log. (An earlier note here said the old code threw keypresses away. That was not
  established: the lost keys were my test harness sending to a window with no X focus. The
  redraw is still the right thing, and it is what made the Enter path verifiable.)

- **Delete works on the map.** The map answered the arrows, Enter and F2 but not Delete, so
  the view that shows you where the space went was the one view you could not act in. Delete
  on a selected tile is the same bin move as in the list, with the same second press, and the
  map redraws without the tile. Proven in the running app on Linux: on /tmp/demo10 the tile
  for `big.bin` was selected, the first Delete asked, the second answered "Moved big.bin to
  the bin. Restore it from Cleanup. Nothing was deleted." and the log reads
  `moved to the bin: /tmp/demo10/big.bin -> /tmp/demo10/.platmap-bin/.../big.bin`.

- **Ctrl+Shift+N makes a folder in the second pane.** Same `Edits.NewFolder` and the same
  journal as the list, made in the folder the pane is showing, and the pane lists it straight
  away. Proven in the running app on Linux: with the second pane on /tmp/demo9, Ctrl+Shift+N,
  the name typed and Enter left `inbox2` in the folder and the log reads
  `Made the folder inbox2.`

- **F2 renames in the second pane.** The pane's keys act on its own cursor row, so a rename
  there is the same `Edits.Rename` through the same journal as a rename in the list, and a
  refusal is the same sentence. Proven in the running app on Linux: with the second pane on
  /tmp/demo9, F2 on `park`, the name typed and Enter, the row came back as `park3` and the
  log reads `Renamed park to park3.`

- **A filter box in the second pane.** A long folder in the other pane is unusable without
  one: type in the box under its path and only the names that match stay, with the line
  reading "1 items · 1 of 2 match", and Esc clears it. The pane is now built once and
  redrawn in place, because rebuilding it on every keystroke took the focus out of the box
  and swallowed every second letter. Proven in the running app on Linux: typing "su" into
  the filter left `sub` of the two folders in /tmp/demo9 and the count read "1 of 2 match".

- **Drag a row onto a folder in the other pane, either direction.** The mouse version of F6:
  press on a row, drag it, and drop it on a folder row on the other side to move it there.
  Both directions use one helper, so a drop behaves the same whichever side it lands on, and
  a drop that makes no sense is refused with a sentence: dragging `src` onto a folder inside
  it answered "src: A folder cannot be put inside itself. Nothing was moved." What moves is
  whatever is picked when the drag starts, so Ctrl with a click picks several and drags them
  together, and a drop goes through the same `Transfers.To` and the same journal as a paste.
  The drag starts from the window rather than the row because the list is rebuilt on the
  press that picks the row, which is also the press that starts the drag. Proven in the
  running app on Linux: `b.bin` dragged from /tmp/demo9/src onto `dest` in the second pane,
  the log reads `move: 1 of 1 items into /tmp/demo9/dest, 120000 bytes` followed by
  `drag of 1 item(s) ended with Move`, and the status line reads "Moved 1 item (117.2 KB)
  into dest." The other direction was proven the same way: `dest` dragged out of the second
  pane onto `reports` in the list, log `move: 1 of 1 items into /tmp/demo9/src/reports,
  520000 bytes`, status "Moved 1 item (507.8 KB) into reports." 180 tests pass.

- **Two panes side by side.** A second folder beside the list, with its own rows, its own
  sort and its own picks, so a move or a copy does not need a walk: pick rows on one side,
  press F6 to move them or F7 to copy them into the folder the other side is showing. Click
  a side to make it the one the keys act on and the other side draws with a blue edge, Tab
  switches without the mouse, and the second folder is remembered between runs
  (`settings.json`, `splitView` and `splitFolder`). It reads its list from the disk the same
  way the first pane does, so it never shows a folder's top twelve files as if that were the
  folder. The transfer is the same `Transfers.To` and the same journal as a paste, so a
  refusal is a sentence and a move can be put back with Ctrl+Z. Proven in the running app on
  Linux: with the second pane on /tmp/demo9, F6 on `sub` moved it across and the log reads
  `move: 1 of 1 items into /tmp/demo9, 90000 bytes`. Two new tests: the pane and its folder
  survive a save and a load, and the pane is off until it is asked for. 180 tests pass.

### Fixed

- **Search results no longer keep showing files that have gone.** The results are answered from
  the index, and the index is rebuilt in the background after any change; the re-run happened
  before the fresh index was in place, so a file deleted from a result row stayed listed until the
  next search was typed. The results are now asked again once the fresh index exists: after the
  batch delete above the line reads "0 matches in 0.1 ms · 1 files indexed".

- **Alt+Enter shows the whole row from a search result.** The folder view has had this card since
  early on; the search results answered Enter and Shift+Enter and nothing else, so seeing a hit's
  exact path and byte count meant opening the file or showing it in its folder first. Proven in
  the running app on Linux: searched "invoice" in /tmp/demo14, pressed Alt+Enter, and the card
  showed Path /tmp/demo14/invoice-march.bin, Kind BIN file, Size 123,456 bytes (120.6 KB) and the
  modified time, above the results, with nothing opened.

- **Shift with a click picks a range in the second pane.** It used to toggle one row, exactly
  like Ctrl, so picking a folder's worth of files in the pane meant thirty clicks or the arrow
  keys. Shift now picks everything from the row the cursor was on to the row clicked, the same
  answer the list gives, and the two share one piece of code so they cannot drift apart. Proven
  in the running app on Linux: clicked one row, then Shift-clicked the fourth, and the pane's
  title read "6 items · 11.7 KB · 4 picked" with those four rows highlighted. Three new tests
  cover the range; 188 tests pass.

- **Cleanup shows the bin that the deletes actually went to.** Deleting and copying both put
  files in the bin at the folder the app was opened on, but Cleanup read the bin for the folder
  on screen, so standing in a subfolder showed "The bin is empty" while the file sat in the
  root's bin. Cleanup now reads the tree's bin from any folder and the card names the folder it
  is in ("The bin is /tmp/demo12/.platmap-bin").

- **The app's own bin folder is no longer one of your entries.** Deleting a file created
  `.platmap-bin` inside that folder, and it then appeared as a row in the folder view and in the
  second pane, was walked by the scan, and put the file you had just moved to the bin back into
  search results at its bin path. The walk, the search index, the map, the duplicate finder, the
  folder list and the second pane now all skip that folder by name wherever it appears. Cleanup
  reads the bin directly and is unchanged, so Restore still works. Proven in the running app on
  Linux: after `Moved big.bin to the bin`, the folder listed only `keep.bin`, searching `big`
  answered "0 matches" over 1 indexed file, and Cleanup still showed "In the bin: 1 file,
  195.3 KB" with /tmp/demo11/big.bin and its Restore button.

- **Ctrl+C, Ctrl+X and Ctrl+V act on the pane you clicked last.** With two panes open every
  other key already followed the side that was clicked, but these three always read and wrote
  the list, so picking a row in the second pane and pressing Ctrl+C copied the list's rows
  instead. A click anywhere in the pane, not only on a row, now gives it the keys, and Ctrl+V
  puts the held rows into the folder of the side that has them.

- **A sentence about picked folders no longer says 0 B.** A folder listed in a folder view has
  no size until something walks it, so the clipboard line and the copy-to-a-folder question now
  leave the size out instead of claiming zero.

- **Two panes took the window down on the second redraw.** The pane that stays mounted
  between redraws was added to a new panel without being taken out of the old one, so any
  second render with two panes open threw "The control Grid already has a visual parent
  Grid" and closed the app: an arrow key was enough. It is detached before it is re-added.
  Proven in the running app on Linux: with two panes open from the start, five arrow keys, a
  Tab, two more arrows, F5 and another Tab left both panes drawn and the window alive.

## [0.1.7] - 2026-12-14

Recent folders in the sidebar, Ctrl+Z to put back the last move or rename, and
Ctrl+Shift+C or Ctrl+Shift+M to send the picked rows to a folder you type. See
[docs/RELEASE-0.1.7.md](docs/RELEASE-0.1.7.md).

### Added

- **Recent folders in the sidebar.** The last six folders you were in, newest first, each
  with its path underneath, and one click goes back there. It is filled from the same trail
  Alt+Left and Alt+Right walk, so there is one record of where you have been rather than two
  that can disagree; the folder you are standing in is left out of the list. Proven in the
  running app on Linux: drilling into alpha, beta and gamma left RECENT reading gamma, beta,
  alpha, and clicking beta went there with "Went to /tmp/demo8/beta." on the status line.

- **Ctrl+Z puts back the last move or rename.** The journal already holds both paths of
  every move and rename, so the undo is that record walked backwards, written down like any
  other change. It refuses instead of guessing when the file is no longer where the last
  change left it, when something now sits where it came from, or when that folder is gone,
  and it says which of those it is. Copies are not undone: undoing one would mean deleting
  something, and nothing in this app deletes outside the bin on purpose. Core is
  `Undo.LastMove` with 7 tests: a rename, a move into another folder, the undo written down
  as its own move, nothing to undo, a file that has moved on, something in the way, and a
  folder put back with everything inside it. Proven in the running app on Linux: invoice.pdf
  moved to /tmp/demo7-dest with Ctrl+Shift+M, Ctrl+Z put it back and the log reads
  `undo: Put invoice.pdf back to /tmp/demo7/invoice.pdf.`, with the destination empty again.

- **Send the picked rows to a folder you type.** Ctrl+Shift+C copies and Ctrl+Shift+M moves
  the picked rows to a folder named in the one-line box, which starts on the folder you are
  in and offers back the last destination used. Moving a file into a folder you are not
  standing in is the common case, and it should not need walking there first. It goes
  through the same `Transfers.To`, the same journal and the same refusals as a paste, and a
  folder that does not exist is one sentence and nothing moves. Proven in the running app on
  Linux: Ctrl+Shift+M on report.pdf, typed /tmp/demo6-dest, Enter, and the file moved; the
  log reads `move: 1 of 1 items into /tmp/demo6-dest, 250000 bytes`.

## [0.1.6] - 2026-12-14

Details for the selected row, emptying the bin, folders-first ordering and the list keys.
See [docs/RELEASE-0.1.6.md](docs/RELEASE-0.1.6.md).

### Added

- **Alt+Enter shows what is on the selected row.** One card above the list with the whole
  path, what kind of file it is (its extension, or "File, no extension"), the exact byte
  count beside the readable size, and the modified time to the second. A folder adds how
  much is inside it at every depth and how many things sit directly in it, and says "not
  measured yet" instead of a false zero when the scan has not reached it. Alt+Enter again
  puts it away.

- **Empty the bin.** Files moved to the bin were never actually deleted, so the space never
  came back: the bin grew forever and the only way out was to empty the folder by hand.
  The Cleanup screen now opens with what is in the bin and how much space it holds, and one
  button that empties it. It is the only thing in the app that deletes for good, so it says
  the count and the size, waits for a second press, and turns red in between; Restore stays
  beside each file. `Bin.Empty` already journalled every purge, so the record is unchanged.
  Proven in the running app on Linux: two files (781.3 KB) deleted from the folder view,
  the card read "2 items in the bin · 781.3 KB", the first press turned the button red and
  said "Press the button again to delete 2 items in the bin for good", the second press left
  the bin empty and the log reads `emptied the bin in /tmp/demo5: 2 items, 800000 bytes`.

- **Folders first, and the keys a list is expected to answer.** F keeps folders above
  files whatever the column is sorted by, says which way it is in the line above the rows,
  and is remembered between runs (`settings.json`, `foldersFirst`). F5 reads the folder
  again and says how many rows came back, so a file that changed on disk shows its new
  size without leaving the folder. Home and End jump to the first and last row, PageUp and
  PageDown move fifteen rows at a time, and all of them move the pick with the cursor. One
  new test: the folders-first setting survives a save and a load.

## [0.1.5] - 2026-12-14

Copy, cut and paste between folders; the folder list is the whole folder, read from disk;
and an empty folder is listed and can be entered. See
[docs/RELEASE-0.1.5.md](docs/RELEASE-0.1.5.md).

### Added

- **The folder list is the whole folder.** The list used to come from the scan, and the
  scan keeps only a folder's largest twelve files and at most four hundred children so a
  big drive fits in memory: `/usr/lib` showed 68 rows for 83 entries, and files you could
  see in any other file manager were simply not there. The folder view now reads the
  folder itself when you open it, so every entry is listed, sizes and modified times are
  current, and dotfiles appear. Folders the scan has measured keep their real size; a
  folder it never saw shows "—" rather than a false 0 B, and still counts what is directly
  inside it. The rules are Core (`FolderListing.Read`) with 7 tests: twenty files when the
  scan kept two, size and time from the disk, a scanned folder's size, an unscanned
  folder's unknown size, a dotfile, an unreadable folder and a folder that is gone.

### Fixed

- **An empty folder is in the list.** The walk dropped any folder with nothing in it, so a
  folder you had just made disappeared the moment it was created, and there was no way to
  put anything into it: you could make `reports`, and then it was not there to open. Empty
  folders are listed now, with 0 bytes and 0 items, and they draw no tile on the map
  because they hold no bytes. Found while testing copy and paste, which could not paste
  into a folder that had just been made.

- **Enter on an empty folder goes into it.** Enter decided "folder or file" by whether the
  row had children, so an empty folder was handed to the system to open instead of being
  walked into; the same test decided a double click on the map. Both ask whether the row
  is a file now. After Ctrl+Shift+N the new folder is also the row that is selected, so
  Enter and Ctrl+V act on it straight away.

### Added

- **Copy, cut and paste between folders.** Ctrl+C holds the picked rows, Ctrl+X holds
  them to move, Ctrl+V puts them into the folder on screen, and the line above the rows
  says what landed and how big it is ("Copied 1 item (234.4 KB) into inbox."). A folder
  copies with everything inside it, and every copy and move goes through the same journal
  as a delete, written before the file system is touched. A name that is already in the
  destination stops that item instead of overwriting it, and the sentence names the file
  and the reason; the rest of the batch still goes. Copying a folder into itself, pasting
  a row back into the folder it is already in, and a source that has gone each get their
  own sentence. The rules are Core (`Edits.CopyTo`, `Edits.MoveTo`, `Transfers.To`) with
  10 tests: the bytes in both places, the journal entry, a taken name, pasting where it
  already is, a folder into itself, a folder with its contents, a missing file in the
  batch, the summary wording, an empty batch, and the same file twice. 161 tests pass.

Proven in the running app on Linux: Ctrl+C on a.bin, Enter into inbox, Ctrl+V, and the
log reads `copy: 1 of 1 items into /tmp/demo-copy2/inbox, 500000 bytes`; Ctrl+X on b.bin
and Ctrl+V inside docs moved it, and the log reads `move: 1 of 1 items into
/tmp/demo-copy2/docs, 200000 bytes`; pasting a file back into its own folder answered
"a.bin: It is already in /tmp/demo-copy2. Nothing was copied."

## [0.1.4] - 2026-12-13

Open a file, delete to the bin, rename and new folder, go to a path, back and forward,
sort and filter, and picking several rows at once. See
[docs/RELEASE-0.1.4.md](docs/RELEASE-0.1.4.md).

### Added

- **Pick several rows and move them together.** Ctrl with a click adds a row to the
  selection or takes it out, Shift with a click takes everything from the row you were on
  to the one you clicked, Shift with Up and Down extends it a row at a time, Ctrl+A picks
  every row on screen, and Esc drops back to one. The line above the rows says "3 picked,
  969.4 KB" so the batch is never a guess, and Delete then moves all of them: the first
  press says how many items and how much space, the second moves them through the same
  bin and the same journal as a single delete, and Restore brings each one back. One file
  that refuses to move does not stop the others; the status line says which moved and
  which stayed and why. The picking lives in the window as paths rather than row numbers,
  so a re-sort or a filter keeps the same files picked, and the batch itself is Core
  (`BulkActions.MoveToBin`) with 7 tests: the counts, the bytes, the journal, a missing
  file among the batch, an empty batch, and a folder moved with its contents.

- **Sort and filter the folder view.** Click a column heading to order the rows by name,
  size, item count or modified time; clicking the heading already in use turns it around,
  and the heading shows a ▲ or ▼ so the order on screen is never a guess. S cycles the
  column and Shift+S turns it around, for people who never touch the mouse. `/` opens a
  filter over the folder and the rows narrow as you type, with "4 of 68 names match" in
  the line above them; Enter hands the keyboard back to the rows with the filter still on,
  Esc clears it, and a folder where nothing matches says so instead of looking empty. The
  order stays while you move between folders; the filter does not, so a filter you forgot
  about cannot make the next folder look empty. The rules live in Core
  (`Sorting.Order`, `Filtering.ByName`) with 12 tests: every key, both directions, folders
  first, and the name tie-break that makes two runs agree.

- **Back and forward.** Alt+Left and Alt+Right walk through the folders you opened, in
  the order you opened them, the way a file manager does. A folder you reach by going up,
  by a typed path or by drilling in lands in the same trail; going back and then opening
  something new drops what was ahead, and the ends say "That is the first folder you
  opened" instead of doing nothing.
- **Go to a path.** Ctrl+L opens a one-line box holding the folder you are in; type a
  path, press Enter. A folder inside the drive being read is opened where it stands; a
  path outside it becomes the new folder and the disk is read from there; a path to a
  file opens the folder that holds it with that file selected. A path that does not
  exist is one sentence and nothing changes.
- **Rename and make a folder.** F2 renames the row you have picked, in the folder view,
  the map or a search result, with the extension left out of the selection. Ctrl+Shift+N
  makes a folder in the folder you are in. Both go through the same journal as a move:
  the intent is on disk before the file system is touched, and a refused name says which
  rule it broke rather than "invalid name" - empty, a separator, a character Windows
  forbids, a trailing dot, or a name Windows keeps for a device.

- **Delete to the bin from anywhere.** Delete on a selected row, or on a selected search
  result, moves the file into the bin: the first press arms it and says what will happen,
  the second does it. Same journal, same bin, same Restore as the cleanup screen, and the
  message says so. The tree and the index are refreshed afterwards, and the saved copies
  are dropped first so a deleted file cannot reappear from disk for a moment.

- **Open a file.** Enter on a file row, or a double click, hands it to whatever Windows
  uses for it; in search, Enter opens the file and Shift+Enter shows it in its folder.
  Before this the only thing you could do with a file was look at where it lived.
  Proven by pressing Enter on a `.txt` in the running app and seeing the system's editor
  open that file; the log records `opened /tmp/open-test/docs/note.txt`.

### Fixed

- **A change no longer throws you out of the folder you were in.** After a rename, a new
  folder or a delete, the app re-read the disk and then showed the root of the drive.
  It now comes back to the same folder, with the row that changed still selected, and it
  stays in the view you were using instead of falling back to the map.

- **The sidebar no longer says READ-ONLY.** It said that while the app could already move
  a file to the bin. It now says what changes and what happens to it.

- **Cleanup on a folder the app cannot write to no longer takes the window down.** The
  bin lives inside the scanned folder, so on a drive root without administrator (the
  default on `C:\`) creating it threw and the app aborted. It now shows "Cleanup cannot
  run in this folder" with the reason and a disabled "Cannot move here", and the
  duplicates are still listed. Found by running the cleanup view against a read-only
  folder, which is the shape `C:\` has for a normal user on Windows.

- **Long paths on Windows.** The window now declares `longPathAware`, without which a
  path over 260 characters throws and every folder past it would be reported as
  unreadable. Real drives have them.

### Earlier, up to 0.1.3

What the 0.1.x releases carried, in one place. Each release note has the
numbers from the day it was cut.

#### Added

- **Settings, in one small file.** Start folder, folders never proposed for cleanup
  (protected), folders left out of scans, how many search results to ask for, and the
  log level. Saved to `settings.json` in the app's own folder
  (`%LOCALAPPDATA%\Platmap` on Windows, `~/.local/state/platmap` on Linux). The save
  writes a temporary file and moves it into place, so a crash mid-save cannot leave a
  half-written file. A settings file that cannot be read is renamed aside (never
  deleted), the app starts on the defaults, and it says so. Values outside the usable
  range are brought back rather than obeyed.

- **Names a screen reader can read.** The map canvas, every tile, every folder row and
  every search result carry an accessible name built from the same words the screen
  shows: "photos, 2.6 MB, 57 percent of /tmp/x" with "Folder. Press Enter to open it.",
  and "warm-search.png, 201.9 KB, in /photos. Matched because the folder path contains
  it." The search field is named "Search every file on this drive". A `--a11y-dump` flag
  prints every accessible name in the window so the names can be checked without a
  screen reader; the output above came from it.

- **The map is kept between runs too.** The walked tree is saved next to the index
  (3.3 MB for 132,828 files) and drawn on the next start while the disk is read again in
  the background; the status line says when the map was saved and that it is refreshing.
  Measured on /usr: the process started at 19:33:45.389, the saved map was on screen at
  19:33:45.950, and the fresh walk finished at 19:33:46.712, so the window shows the map
  about 0.76 s before the walk could have produced one. On a drive with millions of
  files that gap is the whole walk. A missing or damaged tree file is ignored, a save
  writes a temporary file and moves it into place, and a refused folder stays marked as
  refused in the saved tree. Six new tests (106 in total).

- **The index is kept between runs.** It is saved to the app's own folder (one file per
  folder indexed, 17.4 MB for 132,828 files) and loaded on the next start, so search
  works before the scan has finished. Measured on /usr, one core: cold start scans and
  builds in 1.27 s then saves in 40 ms; a warm start loads the same index in 194 ms and
  the search answers while the scan is still running. The window also says how fresh
  the index is ("index from 19:49:45"). A missing or damaged index file is ignored, and
  a save writes a temporary file and moves it into place, so a crash cannot leave a
  half-written index. Six new tests (100 in total).

- **A folder that cannot be read says so.** A path that does not exist, or a walk that
  throws, used to leave the window saying "Reading ..." for ever with an empty header.
  Now it says "Cannot read this folder", names the path and the reason, and offers the
  way out: type another folder and read it, try again, or open settings. The sidebar
  says nothing was read, and the reason goes to the log. Verified on Linux: a missing
  path showed the card and a WARN in the log; typing /usr into its box and pressing
  "Read this folder" scanned it in 1.25 s and drew the map.

- **Keyboard for the map and the folder view.** Arrows move a selection (an accent
  outline on a tile, a tinted row in the list), Enter goes into the selected folder,
  Backspace comes back out, and clicking a tile or a row selects it. The keys are
  taken before any control can swallow them, and a text field keeps its own keys.

- **Column spacing in the folder view.** The item count and the date were running
  together ("802026-12-12 05:07"); every column now keeps its gap.

- **First run, and what happens when a folder cannot be read.** On a first launch the
  map carries a short note saying what the app does, that nothing is deleted, how to
  search, and where the settings and the log live; Got it dismisses it for good and
  records that in the settings file. A folder the walk was refused shows as a card
  above the map naming it ("1 folder could not be read, so its size is missing from
  this map"), and every refused folder is written to the log.

- **A settings screen, and protected folders that actually hold.** The window shows
  the settings file it is using, edits the start folder, the result count and the log
  level, and adds or removes protected and excluded folders, with a Save that reports
  when it saved. Protected folders are now honoured by the cleanup plan itself: a file
  inside one is never proposed for moving, and the plan says why it was kept.

- **A log file a person can send.** One line per event, with the time and the level:
  start, the scan with its file count and seconds, the index build, search failures.
  It rotates at 2 MB and keeps two older files, so it cannot fill a drive, and a log
  that cannot be written never takes the app down with it.

- `Platmap.Cli settings show|set|protect|unprotect|exclude|results|loglevel` and
  `Platmap.Cli log [path|test]`.

- Six new tests on protected folders (94 in total): defaults, round trip, a broken file set aside, values
  clamped, duplicates dropped, log lines and levels, rotation, and an unwritable log.

Measured on /usr: scan logged at 1.20 s for 132,828 files, index built in 0.14 s.

Verified on Linux: pressing Got it removed the note, set `firstRunDone` in

settings.json and logged it; a folder with no read permission produced the card and a

WARN line in the log. Screenshot: `docs/screenshots/first-run-light.png`.

Saving from the screen wrote the file and logged it (`settings saved: 1 protected,

0 excluded, 120 results, log level info`); screenshot in

`docs/screenshots/settings-light.png`.

- **Whole-machine index and search, in the core.** Every file's name, folder,
  size and modified time in one index that saves to a single file and loads
  without a rescan. On a real tree: 132,828 files indexed in 1.41 s including the
  scan, a 17.4 MB index file, and queries answered in 3-6 ms. Ranking prefers
  an exact name, then a prefix, then a word inside the name, then a substring, and
  only then the folder path. Several words must all appear, and a match only in the
  folder path is dropped when the query has more than one word.

- **A word index under the search.** Each file contributes the words in its path;
  a query word is matched against the dictionary of words (a few hundred thousand)
  instead of against every file, so only the files holding a matching word are
  scored. Words match anywhere inside a word, so "photo" still finds
  "myphoto.jpg". A word that appears in more than a tenth of the drive, a query
  shorter than two characters, or a query carrying a separator ("usr/lib") falls
  back to the plain scan, which keeps the answers identical.

- `Platmap.Cli index <root> <out.idx>` and `Platmap.Cli search <idx> "<query>"`.
  `--scan` forces the plain scan so the two paths can be compared.

- **Search in the window.** A search field over the whole drive: type, and every
  file whose name or folder holds all of the words appears with its size, its
  folder, and the reason it matched ("the name is exactly this", "the name starts
  with it", "the folder path contains it"). Up and Down move, Enter shows the file
  in its folder, Esc clears, Ctrl+F jumps to the field. Measured on /usr in the
  window: "font" answered in 7.7 ms over 132,828 files, "egypt" in 2.5 ms. The
  index is built in the background after the scan, so the window stays usable
  while it is built.

- **Storage map.** A read-only walk of a folder tree, drawn as a treemap where a
  tile's area is exactly the number of bytes it stands for. Drill in, go back,
  and the map answers the question the tree cannot: where the space went.

- **Folder view.** The same data as a sortable list: name, size, share of the
  folder, item count, modified time. Double click to descend.

- **Duplicate finder.** Size groups first, then a 64 KB head hash, then a full
  hash. A group is only called exact when every member was hashed in full;
  anything matched on a prefix is labelled that way and can never be cleaned.

- **Suggestion engine.** Read-only proposals with their evidence, their risk and
  a sentence about what goes wrong if the call was wrong. Protected paths are
  filtered in code, so a folder you name is never proposed.

- **Journal and bin.** An intent is written and flushed to disk before a file
  moves; a second line records what happened. A run killed in between is read
  back on the next start and either completed or reported as never having
  happened. The bin lives inside the scanned root, so a move is a rename.

- **Cleanup gate.** Re-reads every file (size, modified time, fresh hash) at the
  moment of the move, refuses anything that changed, refuses links and junctions,
  and never proposes the whole duplicate group.

- **Measurement tool.** A small console app that walks a drive and reports files,
  seconds and the slowest folders, for deciding whether the fast path is needed.

- 65 unit tests, plus a harness that kills the process mid-move on purpose and
  checks that nothing was lost.

- **Cleanup screen.** Review what could go, see which copy is kept and which moves, arm
  the button and confirm inline, then find the moved files in the bin with Restore on
  each. The screen calls the core through `Platmap.Cli`, so the journal, the bin and the
  four gates have exactly one implementation.

- **The bin is excluded from its own scans.** Files already in the bin were coming back
  as duplicate groups on the next plan; a regression test now plans, moves, re-plans and
  asserts nothing is offered twice.

#### Changed

- The index file is now format 3, carrying the word dictionary: 17.4 MB instead
  of 11.3 MB on the same tree, and it loads in 90 ms instead of 65 ms. Format 2
  files still load; they rebuild the word index on load.

### Known limits

- **Nothing has been run on Windows yet.** Everything here was built, tested and
  screenshotted on Linux under a virtual display. The installer exists and its install,
  launch and uninstall steps have never been carried out on Windows.
- **Search reads names, not contents.** The word index is built from every file's path,
  so a word inside a document is not found.
- **A rename is recorded, not undoable from the app.** The journal holds both names and
  the log says what happened, but there is no "undo rename" button yet.
- **The first scan reads the file system.** The NTFS index reader (the MFT) is designed
  but not written, so the first walk of a large drive takes as long as the disk takes.
- **Dark theme lives in `prototype/` only.** The app draws light; dark is the next screen
  to bring over.
- **No Explorer integration, no clipboard watching.** Not built, not planned for this
  version.

## [0.1.3] - 2026-12-13

Launch from disk, keyboard, settings, log, error states, and the fixes below. See
[docs/RELEASE-0.1.3.md](docs/RELEASE-0.1.3.md).

### Fixed

- **A folder that refuses changes now says so in words.** Moving a file into the bin
  from a read-only folder failed with a raw exception string; it now reads "This folder
  does not allow changes (path). Nothing was moved. Try a folder you own, or run as
  administrator." Whatever could not be moved stays on the cleanup card instead of the
  list emptying and looking as though the duplicate had gone. Proven in the running app
  against a real read-only folder.
- **A full drive, a file held open, and a missing file each get their own sentence**
  instead of an exception message, and the same sentence goes to the log. The disk-full
  branch is unit-tested by injecting the failure; it has not been seen on a real full
  drive.
- **The map no longer changes colour between launches.** Colours came from
  `string.GetHashCode`, which .NET salts per process, so the same folder was a different
  colour every time the app opened. Now a stable FNV-1a hash: two launches give
  byte-identical pixels at the same points on the map.
- "Move 1 files to the bin" reads "Move 1 file to the bin".

## [0.1.2] - 2026-12-13

Search in the window, and the word index under it. See
[docs/RELEASE-0.1.2.md](docs/RELEASE-0.1.2.md).

## [0.1.1] - 2026-12-13

Native desktop build. The interface is an Avalonia window, not a browser page: no
localhost server, no browser. Shipped as a Windows installer (Start menu shortcut,
Add or Remove Programs entry, uninstaller), as a folder zip, and as one portable
executable.

Supersedes 0.1.0, which opened the interface in a browser and is not the app.

## [0.1.0] - 2026-12-13

First downloadable Windows build: unzip, double click `platmap.exe`, and the real
screens open in your browser at a local address. It has not been launched on
Windows yet; see [docs/RELEASE-0.1.0.md](docs/RELEASE-0.1.0.md) for exactly what
has been run where.
