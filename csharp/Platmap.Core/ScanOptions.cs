namespace Platmap.Core;

/// <summary>How far the walk has got: files, folders, and the folder it is reading now.</summary>
public sealed record ScanProgress(long Files, long Folders, string Folder);

public sealed class ScanOptions
{
    /// <summary>Workers used to walk the tree. 1 makes the walk single threaded and deterministic in time only.</summary>
    public int Threads { get; init; } = Environment.ProcessorCount;

    /// <summary>Folders never descended into, compared by full path.</summary>
    public ISet<string> Skip { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Folder names never descended into, wherever they appear. The app's own bin is the
    /// default: a file moved there is out of the person's folders, and it must not come back
    /// in the map, the search index or the duplicate finder.
    /// </summary>
    public ISet<string> SkipNames { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Bin.DefaultFolderName };

    /// <summary>How many of a folder's largest files are kept as child nodes. Folders are always kept.</summary>
    public int TopFilesPerFolder { get; init; } = 12;

    /// <summary>Children kept per folder in the result, largest first.</summary>
    public int MaxChildren { get; init; } = 400;

    /// <summary>Keep every file's path, size and modified time, not only the largest per folder.</summary>
    public bool CollectFiles { get; init; }

    /// <summary>True when a folder could not be read; the walk continues.</summary>
    public Action<string>? OnDenied { get; init; }

    /// <summary>
    /// What the walk has found so far, at most a few times a second. It is the only way a
    /// person can tell a slow read from a frozen window.
    /// </summary>
    public Action<ScanProgress>? OnProgress { get; init; }

    /// <summary>Cancelling stops the walk early; the result keeps what it had read by then.</summary>
    public CancellationToken Cancel { get; init; }
}
