namespace Platmap.Core;

public sealed record UndoResult(bool Ok, string Sentence);

/// <summary>
/// Putting back the last thing that changed a folder. The journal already holds every move,
/// rename and copy with both paths, so the undo is the same record walked backwards, journalled
/// like any other change. A move is walked back to where it came from; a copy is taken back by
/// moving the copy into the bin, so it can still be restored, because nothing in this app
/// deletes outside the bin on purpose.
/// </summary>
public static class Undo
{
    /// <summary>
    /// The newest thing that can be taken back: a move, a rename or a copy. New folders are
    /// skipped, since taking one back would mean deleting a folder.
    /// </summary>
    public static UndoResult Last(Bin bin)
    {
        var last = bin.Journal.Records.LastOrDefault(r =>
            r.State == "done" && r.Dst is not null &&
            (r.Op == JournalOp.Move || (r.Op == JournalOp.Create && r.Src is not null)));

        if (last is null)
            return new UndoResult(false, "There is nothing to undo: no move, rename or copy has been written down yet.");
        if (last.Op == JournalOp.Move) return LastMove(bin.Journal);
        return TakeBackCopy(bin, last);
    }

    /// <summary>
    /// A copy is taken back by putting the copy itself in the bin. The original is untouched,
    /// and what goes to the bin can be restored from Cleanup, so an undo still never deletes.
    /// </summary>
    private static UndoResult TakeBackCopy(Bin bin, JournalRecord copy)
    {
        var made = copy.Dst!;
        var name = Path.GetFileName(made.TrimEnd(Path.DirectorySeparatorChar));
        bool isDir = Directory.Exists(made);

        if (!isDir && !File.Exists(made))
            return new UndoResult(false, $"{name} is not where the copy left it, so nothing was taken back.");

        try
        {
            bin.Move(made, "undo of a copy");
        }
        catch (Exception ex)
        {
            var (_, sentence) = Failures.Describe(ex, made, past: "taken back", noun: "undo");
            return new UndoResult(false, sentence);
        }

        return new UndoResult(true,
            $"Took the copy back: {name} is in the bin. Restore it from Cleanup. Nothing was deleted.");
    }
    public static UndoResult LastMove(Journal journal, string reason = "undo")
    {
        var last = journal.Records
            .LastOrDefault(r => r.Op == JournalOp.Move && r.State == "done" && r.Src is not null && r.Dst is not null);

        if (last is null)
            return new UndoResult(false, "There is nothing to undo: no move or rename has been written down yet.");

        var from = last.Dst!;
        var to = last.Src!;
        var name = Path.GetFileName(from.TrimEnd(Path.DirectorySeparatorChar));

        bool isDir = Directory.Exists(from);
        if (!isDir && !File.Exists(from))
            return new UndoResult(false, $"{name} is not where the last change left it, so nothing was put back.");

        if (File.Exists(to) || Directory.Exists(to))
            return new UndoResult(false, $"There is already something at {to}, so nothing was put back.");

        var parent = Path.GetDirectoryName(to);
        if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent))
            return new UndoResult(false, $"The folder it came from is gone ({parent}), so nothing was put back.");

        var id = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N")[..6];
        journal.Begin(id, JournalOp.Move, from, to, last.Bytes, reason);
        try
        {
            if (isDir) Directory.Move(from, to);
            else File.Move(from, to);
        }
        catch (Exception ex)
        {
            journal.Finish(id, "failed", ex.Message);
            var (_, sentence) = Failures.Describe(ex, from, past: "put back", noun: "undo");
            return new UndoResult(false, sentence);
        }
        journal.Finish(id, "done");
        return new UndoResult(true, $"Put {name} back to {to}.");
    }
}
