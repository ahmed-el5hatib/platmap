namespace Platmap.Core;

/// <summary>What happened when a set of files was copied or moved into one folder.</summary>
public sealed record TransferResult(bool Copied, int Done, int Total, long Bytes, string Destination, IReadOnlyList<(string Path, string Sentence)> Failed)
{
    public bool AllDone => Failed.Count == 0;

    private string Verb => Copied ? "Copied" : "Moved";

    public string Summary
    {
        get
        {
            var into = Path.GetFileName(Destination.TrimEnd(Path.DirectorySeparatorChar));
            if (Total == 0) return "Nothing was picked, so nothing was " + (Copied ? "copied." : "moved.");

            if (AllDone)
                return Total == 1
                    ? $"{Verb} 1 item ({Units.Human(Bytes)}) into {into}."
                    : $"{Verb} {Done} items ({Units.Human(Bytes)}) into {into}.";

            var rest = string.Join(" ", Failed.Select(f => Path.GetFileName(f.Path) + ": " + f.Sentence));
            if (Done == 0) return Failed.Count == 1 ? rest : $"Nothing was {(Copied ? "copied" : "moved")}. {rest}";
            return $"{Verb} {Done} of {Total} items ({Units.Human(Bytes)}) into {into}. The rest stayed. {rest}";
        }
    }
}

/// <summary>
/// Copying and moving several files at once. Each one goes through the same journal as a
/// single change, and one refusal does not stop the others.
/// </summary>
public static class Transfers
{
    public static TransferResult To(Edits edits, IEnumerable<string> paths, string destinationFolder, bool copy)
    {
        int done = 0;
        long bytes = 0;
        var failed = new List<(string Path, string Sentence)>();

        foreach (var path in paths)
        {
            long size = Edits.SizeOf(path, Directory.Exists(path));
            var result = copy ? edits.CopyTo(path, destinationFolder) : edits.MoveTo(path, destinationFolder);
            if (result.Ok)
            {
                done++;
                bytes += size;
            }
            else
            {
                failed.Add((path, result.Sentence));
            }
        }

        return new TransferResult(copy, done, done + failed.Count, bytes, destinationFolder, failed);
    }
}
