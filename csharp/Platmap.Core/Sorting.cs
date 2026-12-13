namespace Platmap.Core;

/// <summary>What a list of folder entries can be ordered by.</summary>
public enum SortKey
{
    Name,
    Size,
    Items,
    Modified,
}

/// <summary>
/// Ordering for the folder view. Lives here rather than in the window so the rules can
/// be tested: every key, both directions, and the tie-break that makes two runs agree.
/// </summary>
public static class Sorting
{
    /// <summary>
    /// The default direction for a key: names read A to Z, but sizes, item counts and
    /// times are asked for as "the biggest, the fullest, the newest" first.
    /// </summary>
    public static bool DefaultAscending(SortKey key) => key == SortKey.Name;

    public static List<Node> Order(IEnumerable<Node> nodes, SortKey key, bool ascending, bool foldersFirst = false)
    {
        var list = nodes.ToList();
        list.Sort((a, b) => Compare(a, b, key, ascending, foldersFirst));
        return list;
    }

    private static int Compare(Node a, Node b, SortKey key, bool ascending, bool foldersFirst)
    {
        if (foldersFirst)
        {
            bool aFolder = !a.IsFile, bFolder = !b.IsFile;
            if (aFolder != bFolder) return aFolder ? -1 : 1;
        }

        int by = key switch
        {
            SortKey.Name => 0,
            SortKey.Size => a.Bytes.CompareTo(b.Bytes),
            SortKey.Items => a.ItemCount.CompareTo(b.ItemCount),
            SortKey.Modified => Nullable.Compare(a.Modified, b.Modified),
            _ => 0,
        };

        if (key == SortKey.Name)
        {
            int names = NameOrder(a, b);
            return ascending ? names : -names;
        }

        if (!ascending) by = -by;
        // Ties are broken by name, always A to Z, so the same folder twice in a row
        // gives the same list instead of whatever order the walk happened to finish in.
        return by != 0 ? by : NameOrder(a, b);
    }

    /// <summary>Case-insensitive first so "apple" sits with "Apple", ordinal second so it is total.</summary>
    private static int NameOrder(Node a, Node b)
    {
        int by = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        return by != 0 ? by : string.CompareOrdinal(a.Name, b.Name);
    }
}

/// <summary>Narrowing a folder's entries to the names that contain what was typed.</summary>
public static class Filtering
{
    public static List<Node> ByName(IEnumerable<Node> nodes, string? text)
    {
        var needle = (text ?? "").Trim();
        if (needle.Length == 0) return nodes.ToList();
        return nodes.Where(n => n.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)).ToList();
    }
}
