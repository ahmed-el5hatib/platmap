using System.Collections.Concurrent;
using System.Diagnostics;

namespace Platmap.Core;

public sealed record FileEntry(string Path, long Bytes, DateTimeOffset Modified);

public sealed class ScanResult
{
    public required Node Root { get; init; }

    /// <summary>Every file found, when the scan was asked to collect them. Empty otherwise.</summary>
    public IReadOnlyList<FileEntry> Files { get; init; } = Array.Empty<FileEntry>();

    public bool FilesCollected { get; init; }
    public long FileCount { get; init; }
    public long Folders { get; init; }
    public double Seconds { get; init; }
    public IReadOnlyList<string> Denied { get; init; } = Array.Empty<string>();
    public double FilesPerSecond => Seconds > 0 ? FileCount / Seconds : 0;

    /// <summary>True when the walk was stopped early; the counts cover what it did read.</summary>
    public bool Stopped { get; init; }

    /// <summary>Set when this result came from a saved tree rather than a fresh walk.</summary>
    public DateTimeOffset? FromCacheAt { get; init; }
}

/// <summary>
/// Portable read-only walk. Opens folders, reads entry metadata, never writes.
/// The Windows MFT backend implements the same result shape.
/// </summary>
public static class Walker
{
    private sealed class DirRec
    {
        public string Path = "";
        public string? Parent;
        public long FileBytes;
        public int FileCount;
        public long SelfMs;
        public bool Denied;
        public DateTimeOffset? Modified;
        public readonly List<string> Subdirs = new();
        public readonly List<(string Name, long Size)> TopFiles = new();
        public List<FileEntry>? AllFiles;
    }

    public static ScanResult Scan(string root, ScanOptions? options = null)
    {
        options ??= new ScanOptions();
        root = Path.GetFullPath(root);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);

        var sw = Stopwatch.StartNew();
        var dirs = new ConcurrentDictionary<string, DirRec>(StringComparer.OrdinalIgnoreCase);
        var denied = new ConcurrentBag<string>();
        var progress = new Progress(options);
        WalkTree(root, dirs, denied, options, progress);
        sw.Stop();
        progress.Done(root);

        // Deepest first so a folder's total includes its subfolders before its parent reads it.
        foreach (var d in dirs.Values.OrderByDescending(d => Depth(d.Path)))
        {
            if (d.Parent is null) continue;
            if (dirs.TryGetValue(d.Parent, out var p)) p.FileBytes += d.FileBytes;
        }

        var rootRec = dirs[root];
        var node = Build(rootRec, dirs, options, 0);
        node.SortBySizeDescending();

        var files = new List<FileEntry>();
        if (options.CollectFiles)
        {
            foreach (var d in dirs.Values)
                if (d.AllFiles is not null) files.AddRange(d.AllFiles);
            files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        }

        return new ScanResult
        {
            Root = node,
            Files = files,
            FilesCollected = options.CollectFiles,
            FileCount = dirs.Values.Sum(d => (long)d.FileCount),
            Folders = dirs.Count,
            Seconds = sw.Elapsed.TotalSeconds,
            Denied = denied.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList(),
            Stopped = options.Cancel.IsCancellationRequested,
        };
    }

    private static int Depth(string path) => path.Count(c => c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar);

    private static Node Build(DirRec rec, ConcurrentDictionary<string, DirRec> dirs, ScanOptions opt, int depth)
    {
        var node = new Node
        {
            Name = rec.Parent is null ? rec.Path : Path.GetFileName(rec.Path.TrimEnd(Path.DirectorySeparatorChar)),
            Path = rec.Path,
            Bytes = rec.FileBytes,
            Denied = rec.Denied,
            ItemCount = rec.Subdirs.Count + rec.FileCount,
            Modified = rec.Modified,
        };

        if (depth >= 512) return node;

        var kids = new List<Node>();
        foreach (var sub in rec.Subdirs)
        {
            if (!dirs.TryGetValue(sub, out var child)) continue;
            // A folder with nothing in it still belongs in the list: it is a place you can
            // go into and paste into, and a folder you have just made is exactly that. It
            // draws no tile on the map because it has no bytes, which is honest.
            kids.Add(Build(child, dirs, opt, depth + 1));
        }
        foreach (var (name, size) in rec.TopFiles)
        {
            var path = Path.Combine(rec.Path, name);
            var hit = rec.AllFiles?.FirstOrDefault(f => f.Path == path);
            var mtime = hit?.Modified;
            kids.Add(new Node { Name = name, Path = path, Bytes = size, IsFile = true, Modified = mtime });
        }

        kids.Sort((a, b) => b.Bytes != a.Bytes ? b.Bytes.CompareTo(a.Bytes) : string.CompareOrdinal(a.Name, b.Name));
        for (int i = 0; i < kids.Count && i < opt.MaxChildren; i++) node.Children.Add(kids[i]);
        return node;
    }

    /// <summary>
    /// Counts what the walk has done and hands it to the caller a few times a second. Reporting
    /// on every file would cost more than the walk itself.
    /// </summary>
    private sealed class Progress
    {
        private readonly ScanOptions _opt;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private long _files;
        private long _folders;
        private long _lastMs = -1000;

        public Progress(ScanOptions opt) => _opt = opt;

        public void Folder(string dir)
        {
            Interlocked.Increment(ref _folders);
            Maybe(dir);
        }

        public void Files(string dir, long count)
        {
            Interlocked.Add(ref _files, count);
            Maybe(dir);
        }

        /// <summary>The last word, sent even when the walk was quicker than the throttle.</summary>
        public void Done(string dir) =>
            _opt.OnProgress?.Invoke(new ScanProgress(Interlocked.Read(ref _files), Interlocked.Read(ref _folders), dir));

        private void Maybe(string dir)
        {
            if (_opt.OnProgress is null) return;
            var ms = _clock.ElapsedMilliseconds;
            var last = Interlocked.Read(ref _lastMs);
            if (ms - last < 200) return;
            if (Interlocked.CompareExchange(ref _lastMs, ms, last) != last) return;
            _opt.OnProgress(new ScanProgress(Interlocked.Read(ref _files), Interlocked.Read(ref _folders), dir));
        }
    }

    private static void WalkTree(string root, ConcurrentDictionary<string, DirRec> dirs, ConcurrentBag<string> denied, ScanOptions opt, Progress progress)
    {
        int threads = Math.Max(1, opt.Threads);
        var queue = new BlockingCollection<string>(new ConcurrentStack<string>(), 1 << 20);
        var active = new StrongBox(1);
        dirs[root] = new DirRec { Path = root, Parent = null };
        queue.Add(root);

        var workers = new List<Thread>(threads);
        for (int i = 0; i < threads; i++)
        {
            var t = new Thread(() =>
            {
                while (true)
                {
                    if (opt.Cancel.IsCancellationRequested)
                    {
                        try { queue.CompleteAdding(); } catch (ObjectDisposedException) { }
                        return;
                    }
                    string dir;
                    try { dir = queue.Take(); }
                    catch (InvalidOperationException) { return; }

                    try { ProcessDir(dir, dirs, queue, denied, opt, active, progress); }
                    catch (Exception ex)
                    {
                        if (dirs.TryGetValue(dir, out var r)) r.Denied = true;
                        denied.Add(dir + "  (" + ex.GetType().Name + ")");
                    }

                    if (Interlocked.Decrement(ref active.Value) == 0 && queue.Count == 0)
                    {
                        try { queue.CompleteAdding(); } catch (ObjectDisposedException) { }
                        return;
                    }
                }
            })
            { IsBackground = true, Name = "platmap-walk-" + i };
            workers.Add(t);
            t.Start();
        }
        foreach (var t in workers) t.Join();
    }

    private sealed class StrongBox
    {
        public int Value;
        public StrongBox(int v) => Value = v;
    }

    private static void ProcessDir(string dir, ConcurrentDictionary<string, DirRec> dirs, BlockingCollection<string> queue,
                                   ConcurrentBag<string> denied, ScanOptions opt, StrongBox active, Progress progress)
    {
        if (!dirs.TryGetValue(dir, out var rec))
        {
            rec = new DirRec { Path = dir, Parent = ParentOf(dir) };
            dirs[dir] = rec;
        }

        progress.Folder(dir);
        var sw = Stopwatch.StartNew();
        long found = 0;
        try
        {
            var info = new DirectoryInfo(dir);
            rec.Modified = info.LastWriteTimeUtc;
            foreach (var e in info.EnumerateFileSystemInfos())
            {
                if (opt.Cancel.IsCancellationRequested) break;
                FileAttributes attrs;
                try { attrs = e.Attributes; } catch { continue; }
                if ((attrs & FileAttributes.ReparsePoint) != 0) continue;

                if ((attrs & FileAttributes.Directory) != 0)
                {
                    if (opt.Skip.Contains(e.FullName)) continue;
                    if (opt.SkipNames.Contains(e.Name)) continue;
                    rec.Subdirs.Add(e.FullName);
                }
                else
                {
                    long len = 0;
                    DateTimeOffset mtime = default;
                    try
                    {
                        var fi = (FileInfo)e;
                        len = fi.Length;
                        mtime = fi.LastWriteTimeUtc;
                    }
                    catch { }
                    rec.FileCount++;
                    found++;
                    rec.FileBytes += len;
                    KeepTopFile(rec, e.Name, len, opt.TopFilesPerFolder);
                    if (opt.CollectFiles)
                    {
                        rec.AllFiles ??= new List<FileEntry>();
                        rec.AllFiles.Add(new FileEntry(e.FullName, len, mtime));
                    }
                }
            }
        }
        catch (UnauthorizedAccessException) { rec.Denied = true; denied.Add(dir); opt.OnDenied?.Invoke(dir); }
        catch (DirectoryNotFoundException) { rec.Denied = true; denied.Add(dir); opt.OnDenied?.Invoke(dir); }
        catch (IOException) { rec.Denied = true; denied.Add(dir); opt.OnDenied?.Invoke(dir); }
        sw.Stop();
        rec.SelfMs = sw.ElapsedMilliseconds;
        progress.Files(dir, found);

        if (opt.Cancel.IsCancellationRequested) return;
        foreach (var sub in rec.Subdirs)
        {
            if (dirs.TryAdd(sub, new DirRec { Path = sub, Parent = dir }))
            {
                Interlocked.Increment(ref active.Value);
                queue.Add(sub);
            }
        }
    }

    private static void KeepTopFile(DirRec rec, string name, long size, int keep)
    {
        if (keep <= 0) return;
        if (rec.TopFiles.Count < keep)
        {
            rec.TopFiles.Add((name, size));
            rec.TopFiles.Sort((a, b) => b.Size.CompareTo(a.Size));
            return;
        }
        if (size <= rec.TopFiles[^1].Size) return;
        rec.TopFiles[^1] = (name, size);
        rec.TopFiles.Sort((a, b) => b.Size.CompareTo(a.Size));
    }

    private static string? ParentOf(string dir)
    {
        var trimmed = dir.TrimEnd(Path.DirectorySeparatorChar);
        var idx = trimmed.LastIndexOf(Path.DirectorySeparatorChar);
        if (idx <= 0) return null;
        var parent = trimmed.Substring(0, idx);
        if (parent.Length == 2 && parent[1] == ':') parent += Path.DirectorySeparatorChar;
        return parent.Length == 0 ? null : parent;
    }
}
