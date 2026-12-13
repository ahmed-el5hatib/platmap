# Platmap

A file manager that draws your disk before it lists it. The storage map is nested
rectangles where a tile's area is exactly the bytes it stands for, so the answer to
"where did my space go" is the picture, not a number you have to trust.

Windows is the target. The core is C# and runs on .NET 8; the interface you see below
is a working prototype in the browser, and the WinUI 3 shell over the same core is next.

**[Download the Windows installer](https://github.com/ahmed-el5hatib/platmap/releases/tag/v0.1.3)**:
run `platmap-setup-0.1.3.exe`. It installs to Program Files, adds a Start menu
shortcut, and uninstalls cleanly. There is also a folder zip and a single portable
executable. It has not been launched on Windows yet, and neither has the installer.
[What has run where](docs/RELEASE-0.1.3.md).

**Nothing here deletes a file.** Cleanup moves files into a bin inside the folder, every
move is journalled before it happens, and Restore puts a file back where it came from.

![Search over the whole drive](docs/screenshots/search-light.png)

*Search over 132,828 files: "font" answered in 7.7 ms, each row saying why it matched.*

![The storage map of /usr](docs/screenshots/map-light.png)

*/usr: 132,828 files, 6.2 GB, scanned in 0.4 s. Every tile is proportional to its folder.*

## What works today

| Piece | State |
| --- | --- |
| Read-only scanner | working, 132,828 files in 0.4 s on a Linux tree, ~325,000 files/s |
| Treemap layout | working, area equals bytes, checked numerically |
| Folder view | working, sortable, drill-in |
| Duplicate finder | working, 1,327 groups and 674.5 MB found on /usr |
| Settings and log | working, with a screen in the window:  `settings.json` (start folder, protected folders, exclusions, result count, log level) and a rotating `platmap.log` the user can send |
| Search | working in the window, 132,828 files indexed in 1.41 s, a query answered in 2.5-7.7 ms for selective words (about 60 ms for words that match most of the drive) |
| Suggestion engine | working, read-only, rolls up to a few lines |
| Journal and bin | built and tested |
| Cleanup screen | working: plan, confirm, move to the bin, restore |
| WinUI 3 shell | next |

![The folder view](docs/screenshots/folder-view-light.png)

*The same data as a list: size, share of the folder, item count, modified time.*

![Duplicates](docs/screenshots/duplicates-light.png)

*Duplicates: 132,066 files walked, 33,651 hashed, 674.5 MB recoverable in 4.3 s.*

![The cleanup screen](docs/screenshots/cleanup-before.png)

*Cleanup: two extra copies, 57,500,000 bytes, each row naming the copy that is kept and
the one that moves. The button arms itself and then confirms, inline.*

![After the move](docs/screenshots/cleanup-after.png)

*After: nothing left to propose, and the two files sitting in the bin with Restore on each.*

Dark is the option, light is the default:

![The folder view in dark](docs/screenshots/folder-view-dark.png)

## The rules it is built to

- **Area is size.** A rectangle's area is its bytes, exactly, and a test asserts it
  numerically over sets of 1 to 300 items rather than by eye.
- **Nothing is deleted on the app's word.** Every cleanup proposal carries its
  evidence, its risk, and a sentence about what goes wrong if the call was wrong.
- **A move is a rename.** The bin lives inside the scanned root, so a file is never
  in two places and never in none. Cross-drive moves are refused.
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

65 unit tests plus a harness that kills the process on purpose.

```
csharp/Platmap.Core.Tests/   65 tests: layout, walker, duplicates, suggestions, journal, bin, cleanup gate
csharp/CrashHarness/         moves 3,000 real files so the run can be killed mid-move
```

The kill test: 8 runs, `SIGKILL` at a random moment between 0.15 s and 1.2 s, every
one killed mid-loop. Zero files lost, zero open intents after recovery, 3,000 of 3,000
restored byte-identical. Each run also caught the single operation in flight and
reported it as "the move never happened" rather than guessing.

## Where it is going

The map is the part that exists; the explorer read path, the cleanup screen behind the
journal, and the WinUI 3 shell come next, in that order. The method is written down in
[docs/METHODOLOGY.md](docs/METHODOLOGY.md): vertical slices that end in something
runnable, measured rather than estimated.

## License

MIT — see [LICENSE](LICENSE).
