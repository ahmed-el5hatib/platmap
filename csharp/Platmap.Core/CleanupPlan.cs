namespace Platmap.Core;

public sealed record CleanupItem(string Path, FileExpectation Expected, string SuggestionId, string Reason);

/// <summary>
/// What a cleanup confirm button is allowed to act on. Only groups where every
/// member was fully hashed can become items: a group matched on a prefix is
/// display-only, no matter what the screen shows.
/// </summary>
public sealed class CleanupPlan
{
    public IReadOnlyList<CleanupItem> Items { get; init; } = Array.Empty<CleanupItem>();
    public IReadOnlyList<string> Skipped { get; init; } = Array.Empty<string>();
    public long Bytes => Items.Sum(i => i.Expected.Bytes);

    public static CleanupPlan FromDuplicates(DupesResult dupes, string binFolderName = ".platmap-bin",
        IReadOnlyList<string>? protectedPaths = null)
    {
        var items = new List<CleanupItem>();
        var skipped = new List<string>();
        var protect = protectedPaths ?? Array.Empty<string>();

        foreach (var group in dupes.Groups)
        {
            // The bin holds copies on purpose. Proposing them again would move a file
            // into the bin it is already in, and would count the same bytes twice.
            if (group.Paths.Any(p => BinPathCheck.IsInBin(p, binFolderName))) continue;

            if (!group.Exact)
            {
                skipped.Add($"group of {group.Paths.Count} files at {Units.Human(group.Bytes)} matched on a prefix only; not offered for cleanup");
                continue;
            }
            if (group.Paths.Count < 2)
            {
                skipped.Add("a group of one is not a duplicate");
                continue;
            }

            // Keep the oldest copy: the newer ones are usually the downloads and the copies.
            var keep = DuplicateKeeper.Choose(group.Paths);
            foreach (var path in group.Paths.Where(p => !string.Equals(p, keep, StringComparison.Ordinal)))
            {
                FileExpectation expected;
                try
                {
                    var info = new FileInfo(path);
                    if (!info.Exists) { skipped.Add("gone since the scan: " + path); continue; }
                    if (info.Length != group.Bytes) { skipped.Add("size changed since the scan: " + path); continue; }
                    expected = new FileExpectation(info.Length, info.LastWriteTimeUtc, group.Hash);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    skipped.Add("cannot read " + path + ": " + ex.Message);
                    continue;
                }
                // A folder the user named as protected is never proposed for moving, even
                // when it holds the extra copy: the group is still reported, the file is not.
                var guard = protect.FirstOrDefault(p => IsUnder(path, p));
                if (guard is not null)
                {
                    skipped.Add("kept: " + path + " is inside the protected folder " + guard);
                    continue;
                }
                items.Add(new CleanupItem(path, expected, "dupe:" + group.Hash[..12], "duplicate of " + keep));
            }
        }

        items.Sort((a, b) => b.Expected.Bytes.CompareTo(a.Expected.Bytes));
        return new CleanupPlan { Items = items, Skipped = skipped };
    }

    /// <summary>True when the path is the folder itself or sits inside it.</summary>
    public static bool IsUnder(string path, string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return false;
        var p = path.Replace('\\', '/').TrimEnd('/');
        var f = folder.Replace('\\', '/').TrimEnd('/');
        return p.Equals(f, StringComparison.OrdinalIgnoreCase)
               || p.StartsWith(f + "/", StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record MoveOutcome(string Path, bool Moved, string? Reason, BinEntry? Entry);

internal static class BinPathCheck
{
    public static bool IsInBin(string path, string binFolderName) =>
        path.Replace('\\', '/').Contains("/" + binFolderName + "/", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Which copy to keep. Oldest first, then the shortest path, then plain order, so
/// the choice is the same every time and can be explained in one sentence.
/// </summary>
public static class DuplicateKeeper
{
    public static string Choose(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) throw new ArgumentException("no copies to choose from", nameof(paths));
        return paths
            .Select(p => (Path: p, Modified: Modified(p), Length: p.Length))
            .OrderBy(x => x.Modified)
            .ThenBy(x => x.Length)
            .ThenBy(x => x.Path, StringComparer.Ordinal)
            .First().Path;
    }

    private static DateTimeOffset Modified(string path)
    {
        try { return new FileInfo(path).LastWriteTimeUtc; }
        catch (IOException) { return DateTimeOffset.MaxValue; }
        catch (UnauthorizedAccessException) { return DateTimeOffset.MaxValue; }
    }
}
