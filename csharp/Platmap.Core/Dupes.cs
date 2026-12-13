using System.Security.Cryptography;

namespace Platmap.Core;

public sealed record DuplicateGroup(long Bytes, string Hash, IReadOnlyList<string> Paths, bool Exact)
{
    public long Wasted => Bytes * (Paths.Count - 1);
}

public sealed class DupesOptions
{
    public long MinBytes { get; init; } = 4096;
    public long MaxFullHashBytes { get; init; } = 64L << 20;
    public TimeSpan Budget { get; init; } = TimeSpan.FromSeconds(40);
    public int HeadBytes { get; init; } = 65536;
    public ISet<string> Skip { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
}

public sealed class DupesResult
{
    public long Wasted { get; init; }
    public IReadOnlyList<DuplicateGroup> Groups { get; init; } = Array.Empty<DuplicateGroup>();
    public int TotalGroups { get; init; }
    public long FilesScanned { get; init; }
    public int Hashed { get; init; }
    public double Seconds { get; init; }
    public bool Truncated { get; init; }
}

/// <summary>
/// Finds files with identical content. Read-only: opens files, never changes one.
/// Size first, then the first 64 KB, then the whole file. A group only claims to be
/// exact when the whole file was hashed.
/// </summary>
public static class DuplicateFinder
{
    public static DupesResult Find(string root, DupesOptions? options = null)
    {
        options ??= new DupesOptions();
        var started = DateTime.UtcNow;
        bool OverBudget() => DateTime.UtcNow - started > options.Budget;

        var files = new List<(long Size, string Path)>();
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            FileSystemInfo[] entries;
            try { entries = new DirectoryInfo(dir).GetFileSystemInfos(); }
            catch (UnauthorizedAccessException) { continue; }
            catch (IOException) { continue; }

            foreach (var e in entries)
            {
                if ((e.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                if ((e.Attributes & FileAttributes.Directory) != 0)
                {
                    if (!options.Skip.Contains(e.FullName)) stack.Push(e.FullName);
                    continue;
                }
                long len;
                try { len = ((FileInfo)e).Length; } catch { continue; }
                if (len > 0) files.Add((len, e.FullName));
            }
        }

        var bySize = files.GroupBy(f => f.Size)
                          .Where(g => g.Count() > 1 && g.Key >= options.MinBytes)
                          .OrderByDescending(g => g.Key * g.Count())
                          .ToList();

        var groups = new List<DuplicateGroup>();
        int hashed = 0;
        bool truncated = false;

        foreach (var sizeGroup in bySize)
        {
            if (OverBudget()) { truncated = true; break; }

            var byHead = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var f in sizeGroup)
            {
                try
                {
                    var head = Hashing.File(f.Path, options.HeadBytes);
                    hashed++;
                    if (!byHead.TryGetValue(head, out var list)) byHead[head] = list = new List<string>();
                    list.Add(f.Path);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }

            foreach (var (headKey, sameHead) in byHead)
            {
                if (sameHead.Count < 2) continue;

                if (sizeGroup.Key <= options.MaxFullHashBytes)
                {
                    var byFull = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                    foreach (var path in sameHead)
                    {
                        if (OverBudget()) { truncated = true; break; }
                        try
                        {
                            var full = Hashing.File(path);
                            if (!byFull.TryGetValue(full, out var list)) byFull[full] = list = new List<string>();
                            list.Add(path);
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                    foreach (var (digest, same) in byFull)
                        if (same.Count > 1)
                            groups.Add(new DuplicateGroup(sizeGroup.Key, digest, same.OrderBy(p => p, StringComparer.Ordinal).ToList(), true));
                }
                else
                {
                    groups.Add(new DuplicateGroup(sizeGroup.Key, headKey, sameHead.OrderBy(p => p, StringComparer.Ordinal).ToList(), false));
                }
            }
        }

        groups.Sort((a, b) => b.Wasted != a.Wasted ? b.Wasted.CompareTo(a.Wasted) : string.CompareOrdinal(a.Hash, b.Hash));

        return new DupesResult
        {
            Wasted = groups.Where(g => g.Exact).Sum(g => g.Wasted),
            Groups = groups,
            TotalGroups = groups.Count,
            FilesScanned = files.Count,
            Hashed = hashed,
            Seconds = (DateTime.UtcNow - started).TotalSeconds,
            Truncated = truncated,
        };
    }
}
