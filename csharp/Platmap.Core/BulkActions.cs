namespace Platmap.Core;

/// <summary>What happened to a set of files moved to the bin together.</summary>
public sealed record BulkMoveResult(int Moved, int Total, long Bytes, IReadOnlyList<(string Path, string Sentence)> Failed)
{
    public bool AllMoved => Failed.Count == 0;

    /// <summary>One sentence for the status line: what moved, and what did not and why.</summary>
    public string Summary
    {
        get
        {
            if (Total == 0) return "Nothing was picked, so nothing moved.";
            if (AllMoved)
                return Moved == 1
                    ? $"Moved 1 item ({Units.Human(Bytes)}) to the bin. Restore it from Cleanup. Nothing was deleted."
                    : $"Moved {Moved} items ({Units.Human(Bytes)}) to the bin. Restore them from Cleanup. Nothing was deleted.";

            var rest = string.Join(" ", Failed.Select(f => Path.GetFileName(f.Path) + ": " + f.Sentence));
            return Moved == 0
                ? $"Nothing moved. {rest}"
                : $"Moved {Moved} of {Total} items ({Units.Human(Bytes)}) to the bin. The rest stayed. {rest}";
        }
    }
}

/// <summary>
/// Changing several files in one go. Each file goes through the same journal and the same
/// bin as a single delete, and one refusal does not stop the others: a locked file is a
/// sentence, not an aborted batch.
/// </summary>
public static class BulkActions
{
    public static BulkMoveResult MoveToBin(Bin bin, IEnumerable<string> paths, string? reason = null)
    {
        int moved = 0;
        long bytes = 0;
        var failed = new List<(string Path, string Sentence)>();

        foreach (var path in paths)
        {
            try
            {
                var entry = bin.Move(path, reason);
                moved++;
                bytes += entry.Bytes;
            }
            catch (Exception ex)
            {
                failed.Add((path, Failures.Describe(ex, path).Sentence));
            }
        }

        return new BulkMoveResult(moved, moved + failed.Count, bytes, failed);
    }
}
