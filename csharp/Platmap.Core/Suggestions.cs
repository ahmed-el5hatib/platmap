namespace Platmap.Core;

public enum Risk
{
    /// <summary>Nothing a person would miss; regenerable or already discarded.</summary>
    Low,
    /// <summary>Worth a look before agreeing: could be the only copy of something.</summary>
    Medium,
    /// <summary>Never proposed as a deletion. Reported so the number is not a mystery.</summary>
    ReportOnly,
}

/// <summary>
/// One thing the app thinks could go. It is a proposal with its evidence attached,
/// never an action: nothing here deletes anything.
/// </summary>
public sealed record Suggestion
{
    public required string Id { get; init; }
    public required string Rule { get; init; }
    public required string Title { get; init; }
    public required string Why { get; init; }
    public required IReadOnlyList<string> Paths { get; init; }
    public required long Bytes { get; init; }
    public Risk Risk { get; init; } = Risk.Medium;
    public bool Reversible { get; init; } = true;

    /// <summary>What goes wrong if this was the wrong call.</summary>
    public string IfWrong { get; init; } = "";
}

public sealed class SuggestionContext
{
    /// <summary>Folders that are never proposed for deletion, whatever a rule thinks. Prefix match.</summary>
    public IReadOnlyList<string> Protected { get; init; } = Array.Empty<string>();

    /// <summary>Folders whose contents are safe to clear, such as temp and cache folders.</summary>
    public IReadOnlyList<string> TempRoots { get; init; } = Array.Empty<string>();

    /// <summary>Where installers pile up.</summary>
    public IReadOnlyList<string> DownloadRoots { get; init; } = Array.Empty<string>();

    public TimeSpan InstallerAge { get; init; } = TimeSpan.FromDays(30);
    public TimeSpan OldFileAge { get; init; } = TimeSpan.FromDays(365);
    public long OldFileMinBytes { get; set; } = 500L << 20;
    public DateTimeOffset Now { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>One rule's proposals rolled up, so a screen can say "12 build folders, 486 MB" once.</summary>
public sealed record RuleGroup(string Rule, string Title, IReadOnlyList<Suggestion> Items, long Bytes, Risk Risk);

public sealed class SuggestionReport
{
    public required IReadOnlyList<Suggestion> Suggestions { get; init; }
    public IReadOnlyList<RuleGroup> Groups { get; init; } = Array.Empty<RuleGroup>();
    public long ReclaimableLow { get; init; }
    public long ReclaimableMedium { get; init; }
    public long ReportOnly { get; init; }
}

/// <summary>
/// Turns a scanned tree plus a duplicate report into proposals. Every rule is
/// read-only and every proposal carries its evidence and its risk.
/// </summary>
public static class SuggestionEngine
{
    private static readonly string[] InstallerExtensions = { ".exe", ".msi", ".msix", ".appx", ".iso" };
    private static readonly string[] DumpExtensions = { ".dmp", ".mdmp", ".hdmp" };
    private static readonly string[] BuildArtifactNames = { "node_modules", "target", "obj", "__pycache__", ".venv", ".pytest_cache", ".gradle" };

    public static SuggestionReport Run(ScanResult scan, DupesResult? dupes, SuggestionContext ctx)
    {
        var all = new List<Suggestion>();
        all.AddRange(Duplicates(scan, dupes, ctx));
        all.AddRange(Installers(scan, ctx));
        all.AddRange(Temp(scan, ctx));
        all.AddRange(BuildArtifacts(scan, ctx));
        all.AddRange(OldLargeFiles(scan, ctx));
        all.AddRange(CrashDumps(scan, ctx));

        var clean = all.Where(s => s.Bytes > 0 && !IsProtected(s, ctx)).ToList();
        clean.Sort((a, b) =>
        {
            int byRisk = a.Risk.CompareTo(b.Risk);
            if (byRisk != 0) return byRisk;
            return b.Bytes.CompareTo(a.Bytes);
        });

        var groups = clean
            .GroupBy(s => s.Rule)
            .Select(g =>
            {
                var items = g.ToList();
                var risk = items.Max(i => i.Risk);
                var title = items.Count == 1 ? items[0].Title : $"{items.Count} × {LabelFor(g.Key)}, {Human(items.Sum(i => i.Bytes))}";
                return new RuleGroup(g.Key, title, items, items.Sum(i => i.Bytes), risk);
            })
            .OrderBy(g => g.Risk)
            .ThenByDescending(g => g.Bytes)
            .ToList();

        return new SuggestionReport
        {
            Suggestions = clean,
            Groups = groups,
            ReclaimableLow = clean.Where(s => s.Risk == Risk.Low).Sum(s => s.Bytes),
            ReclaimableMedium = clean.Where(s => s.Risk == Risk.Medium).Sum(s => s.Bytes),
            ReportOnly = clean.Where(s => s.Risk == Risk.ReportOnly).Sum(s => s.Bytes),
        };
    }

    public static bool IsProtected(Suggestion s, SuggestionContext ctx) =>
        s.Paths.Any(p => ctx.Protected.Any(prot => Under(p, prot)));

    internal static bool Under(string path, string prefix)
    {
        if (string.IsNullOrEmpty(prefix)) return false;
        var a = path.Replace('\\', '/').TrimEnd('/');
        var b = prefix.Replace('\\', '/').TrimEnd('/');
        return a.Equals(b, StringComparison.OrdinalIgnoreCase) || a.StartsWith(b + "/", StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<Suggestion> Duplicates(ScanResult scan, DupesResult? dupes, SuggestionContext ctx)
    {
        if (dupes is null) yield break;
        foreach (var group in dupes.Groups.Where(g => g.Exact && g.Paths.Count > 1))
        {
            // Keep the oldest copy; propose the rest. Never propose the whole group.
            var keep = DuplicateKeeper.Choose(group.Paths);
            var drop = group.Paths.Where(p => !string.Equals(p, keep, StringComparison.Ordinal)).ToList();
            yield return new Suggestion
            {
                Id = "dupe:" + group.Hash[..12],
                Rule = "duplicates",
                Title = $"{drop.Count} extra cop{(drop.Count == 1 ? "y" : "ies")} of one {Human(group.Bytes)} file",
                Why = $"Same bytes, checked by hashing the whole file. Keeping the oldest copy, {keep}",
                Paths = drop,
                Bytes = group.Bytes * drop.Count,
                Risk = Risk.Medium,
                IfWrong = "The kept copy is the one that stays; if the copies were deliberately kept in different places, this removes the second location.",
            };
        }
    }

    private static IEnumerable<Suggestion> Installers(ScanResult scan, SuggestionContext ctx)
    {
        foreach (var root in ctx.DownloadRoots)
        {
            var files = Files(scan, root)
                .Where(f => ctx.Now - f.Modified > ctx.InstallerAge)
                .Where(f => InstallerExtensions.Contains(Path.GetExtension(f.Path).ToLowerInvariant()))
                .ToList();
            if (files.Count == 0) continue;
            yield return new Suggestion
            {
                Id = "installers:" + root,
                Rule = "installers",
                Title = $"{files.Count} installers in {Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar))} older than {ctx.InstallerAge.Days} days",
                Why = "Setup files are only needed to install, and these have been sitting unused since before " + ctx.Now.Add(-ctx.InstallerAge).ToString("yyyy-MM-dd"),
                Paths = files.Select(f => f.Path).ToList(),
                Bytes = files.Sum(f => f.Bytes),
                Risk = Risk.Low,
                IfWrong = "You would download the installer again if you needed to reinstall.",
            };
        }
    }

    private static IEnumerable<Suggestion> Temp(ScanResult scan, SuggestionContext ctx)
    {
        foreach (var root in ctx.TempRoots)
        {
            var node = Find(scan.Root, root);
            if (node is null || node.Bytes == 0) continue;
            yield return new Suggestion
            {
                Id = "temp:" + root,
                Rule = "temp",
                Title = $"{Human(node.Bytes)} in temporary files",
                Why = "Temp folders are meant to be emptied. Files still open by a running program are skipped, not deleted.",
                Paths = new[] { node.Path },
                Bytes = node.Bytes,
                Risk = Risk.Low,
                IfWrong = "A program using a temp file right now would have to rebuild it.",
            };
        }
    }

    private static IEnumerable<Suggestion> BuildArtifacts(ScanResult scan, SuggestionContext ctx)
    {
        var claimed = new List<string>();
        foreach (var node in Walk(scan.Root))
        {
            if (node.IsFile || node.Bytes == 0) continue;
            var name = node.Name.ToLowerInvariant();
            if (!BuildArtifactNames.Contains(name)) continue;
            // node_modules inside node_modules: the outer one already covers it.
            if (claimed.Any(c => Under(node.Path, c))) continue;
            claimed.Add(node.Path);
            yield return new Suggestion
            {
                Id = "artifact:" + node.Path,
                Rule = "build-artifacts",
                Title = $"{node.Name} in {Path.GetFileName(Path.GetDirectoryName(node.Path.TrimEnd(Path.DirectorySeparatorChar)))}",
                Why = "Rebuildable from the project's own files: " + Human(node.Bytes) + " of dependencies or build output.",
                Paths = new[] { node.Path },
                Bytes = node.Bytes,
                Risk = Risk.Low,
                IfWrong = "The next build or install downloads it again.",
            };
        }
    }

    private static IEnumerable<Suggestion> OldLargeFiles(ScanResult scan, SuggestionContext ctx)
    {
        var big = Files(scan, scan.Root.Path)
            .Where(f => f.Bytes >= ctx.OldFileMinBytes)
            .Where(f => ctx.Now - f.Modified > ctx.OldFileAge)
            .OrderByDescending(f => f.Bytes)
            .Take(25)
            .ToList();
        if (big.Count == 0) yield break;
        yield return new Suggestion
        {
            Id = "old-large",
            Rule = "old-large-files",
            Title = $"{big.Count} large files untouched for over {ctx.OldFileAge.Days} days",
            Why = "Nothing has opened these in a year. Shown so you can decide, not because they are obviously junk.",
            Paths = big.Select(f => f.Path).ToList(),
            Bytes = big.Sum(f => f.Bytes),
            Risk = Risk.Medium,
            IfWrong = "One of them is the only copy of something you archived and forgot about.",
        };
    }

    private static IEnumerable<Suggestion> CrashDumps(ScanResult scan, SuggestionContext ctx)
    {
        var dumps = Files(scan, scan.Root.Path)
            .Where(f => DumpExtensions.Contains(Path.GetExtension(f.Path).ToLowerInvariant()))
            .ToList();
        if (dumps.Count == 0) yield break;
        yield return new Suggestion
        {
            Id = "dumps",
            Rule = "crash-dumps",
            Title = $"{dumps.Count} crash dumps",
            Why = "Memory dumps left behind by crashed programs. Only useful for debugging that crash.",
            Paths = dumps.Select(f => f.Path).ToList(),
            Bytes = dumps.Sum(f => f.Bytes),
            Risk = Risk.Low,
            IfWrong = "A crash you wanted to investigate can no longer be investigated.",
        };
    }

    private static IEnumerable<Node> Walk(Node node)
    {
        yield return node;
        foreach (var child in node.Children)
            foreach (var n in Walk(child))
                yield return n;
    }

    private static IEnumerable<FileEntry> Files(ScanResult scan, string path)
    {
        if (!scan.FilesCollected) yield break;
        foreach (var f in scan.Files)
            if (Under(f.Path, path)) yield return f;
    }

    internal static Node? Find(Node root, string path)
    {
        if (string.Equals(root.Path.TrimEnd(Path.DirectorySeparatorChar), path.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            return root;
        foreach (var child in root.Children)
        {
            var hit = Find(child, path);
            if (hit is not null) return hit;
        }
        return null;
    }

    private static string LabelFor(string rule) => rule switch
    {
        "build-artifacts" => "build and dependency folders",
        "installers" => "old installers",
        "temp" => "temp folders",
        "duplicates" => "duplicate files",
        "old-large-files" => "large files untouched for a year",
        "crash-dumps" => "crash dumps",
        _ => rule,
    };

    public static string Human(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double v = bytes;
        int u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return v.ToString(u == 0 ? "0" : "0.0") + " " + units[u];
    }
}
