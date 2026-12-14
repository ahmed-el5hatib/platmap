# How this project is built

These are the working rules, written down so they survive a change of mood, a busy
week, or a new person reading the repository.

## The five rules

1. **Vertical slices.** Every slice ends with something you can see and run. Not a
   layer that exists only in code, not "the storage engine" with nothing on screen:
   a slice is scanner and map together, or duplicates and the screen that shows them.
2. **Measure, build, verify on real data, screenshot, report.** In that order. A
   number in a report comes from a real tree, not from an estimate, and the
   screenshot is of the thing running rather than of a drawing of it.
3. **Nothing destructive ships before the journal, the bin and undo.** Non-negotiable.
   The order is fixed: journal, then bin, then the button that uses them.
4. **A performance budget per interaction, measured rather than estimated.** Every
   interaction that a person waits on has a number it must beat, and the number is
   checked on real data before the slice is called done.
5. **A slice is not done until two questions are answered.** How many steps does the
   user take to do this task, and what happens when they get it wrong.

## The UX rules

- **Everything reversible.** Undo and the bin, not a confirmation dialog and a hope.
- **Keyboard first, mouse optional.** Every action has a key, and the pointer is a
  convenience rather than the only way through.
- **No modal dialog where an inline control works.** A modal steals the screen and
  the context with it.
- **Every number on screen carries its reason.** A size, a saving, a count: the
  screen says where it came from, and a proposal says what happens if it is wrong.
- **Nothing blocks the UI.** Scanning runs in the background and results stream in
  as they arrive; the window stays usable while a drive is being read.

## What that looks like in practice

The storage map slice: the scanner was measured first (132,828 files in 0.4 s), then
the map was drawn from the real tree, then the area-equals-size rule was checked
numerically, then screenshots were taken of it running, then it was reported with the
numbers in it.

The cleanup slice has not shipped, and will not, until the journal and the bin behind
it are proven. They are: 8 killed runs, no files lost, everything restored. The button
that uses them is still unbuilt, which is the honest state of the destructive path.

## A measurement that stopped a feature

The launch path was measured on a synthetic tree of 200,000 files in 2,020 folders
(`Platmap.Measure reuse <root>` reproduces it):

| Pass | Time | What it does |
| --- | --- | --- |
| Full walk (shipped) | 0.43-0.46 s | reads every file's size and time |
| Reuse unchanged folders | 0.025 s | reads only each folder's modified time, keeps the saved file list for folders that did not move |

Seventeen times faster, and it was not shipped, because of what it would have said.
Changing a file in place from 5,000 to 9,000 bytes left its folder's modified time
untouched, and the reuse pass reported that folder as unchanged: it would have kept
showing the old size. A folder that vanishes is caught (its parent moves), a root that
is gone throws and has to fall back to a full walk, and a different disk at the same
path makes every saved folder look gone. The first case alone is a silently wrong
number, which is the one thing this project does not ship.

So the full walk stays, in the background, with the saved map on screen while it runs.

## Reporting

One short message per landed slice, with its screenshot and its real numbers, as it
lands. Not batched at the end of the week, and not a plan in place of the thing.
