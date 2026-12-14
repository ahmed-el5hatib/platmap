namespace Platmap.Core;

/// <summary>
/// One folder's entries, read from the disk when the folder is opened rather than taken
/// from the scan. The scan keeps only a folder's largest files (and a capped number of
/// children) so a big drive fits in memory; a list that hides files is not a file
/// manager. Sizes for folders come from the scan when it knows them, and are shown as
/// unknown rather than zero when it does not.
/// </summary>
public static class FolderListing
{
    public sealed record Result(bool Ok, string Problem, List<Node> Entries);

    public static Result Read(string folder, IReadOnlyDictionary<string, Node>? scanned = null)
    {
        var entries = new List<Node>();
        try
        {
            var dir = new DirectoryInfo(folder);
            if (!dir.Exists) return new Result(false, "That folder is gone. Nothing was read.", entries);

            foreach (var info in dir.EnumerateFileSystemInfos())
            {
                bool isFile = info is FileInfo;
                // The app's own bin is not one of the person's entries. Its contents are still
                // listed when it is the folder being read, so nothing is actually hidden.
                if (!isFile && Bin.IsOwnFolderName(info.Name)) continue;
                var node = new Node
                {
                    Name = info.Name,
                    Path = info.FullName,
                    IsFile = isFile,
                    Modified = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero).ToLocalTime(),
                };

                if (isFile)
                {
                    node.Bytes = ((FileInfo)info).Length;
                }
                else if (scanned is not null && scanned.TryGetValue(info.FullName, out var known) && !known.IsFile)
                {
                    node.Bytes = known.Bytes;
                    node.ItemCount = known.ItemCount;
                }
                else
                {
                    // Not in the scan (past the cap, or new since it ran): the bytes are
                    // unknown, but how many things are directly inside it is one cheap read.
                    node.BytesKnown = false;
                    node.ItemCount = CountDirect(info.FullName);
                }

                entries.Add(node);
            }

            return new Result(true, "", entries);
        }
        catch (Exception ex)
        {
            var (_, sentence) = Failures.Describe(ex, folder, past: "read", noun: "read");
            return new Result(false, sentence, entries);
        }
    }

    private static int CountDirect(string folder)
    {
        try { return new DirectoryInfo(folder).EnumerateFileSystemInfos().Count(); }
        catch { return 0; }
    }
}
