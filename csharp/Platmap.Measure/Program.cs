using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using Platmap.Core;

namespace Platmap.Measure;

internal sealed class DirRec
{
    public string Path = "";
    public string? Parent;
    public long FileBytes;
    public int FileCount;
    public long Entries;
    public long SelfMs;
    public bool Denied;
    public string? Error;
    public List<string> Subdirs = new();
    public List<(string Name, long Size)> TopFiles = new();
}

internal static class Program
{
    private static readonly bool IsWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    private const int TopFilesPerDir = 12;

    private static int Main(string[] args)
    {
        if (args.Length > 1 && args[0] == "reuse") return Reuse.Run(args[1], args.Length > 2 ? args[2] : null);
        string? root = null;
        string? outPath = null;
        bool pause = args.Length == 0;
        int threads = Environment.ProcessorCount;

        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a == "--out" && i + 1 < args.Length) outPath = args[++i];
            else if (a == "--pause") pause = true;
            else if (a == "--threads" && i + 1 < args.Length) int.TryParse(args[++i], out threads);
            else if (a == "--help" || a == "-h") { PrintHelp(); return 0; }
            else if (!a.StartsWith("--", StringComparison.Ordinal)) root = a;
        }

        if (string.IsNullOrWhiteSpace(root))
            root = IsWindows ? (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:") + "\\" : "/";

        if (IsWindows && root.Length == 2 && root[1] == ':') root += "\\";
        try { root = Path.GetFullPath(root); }
        catch (Exception ex) { Console.Error.WriteLine("Bad path: " + ex.Message); return 2; }

        if (!Directory.Exists(root))
        {
            Console.Error.WriteLine("Not a folder: " + root);
            return 2;
        }

        if (outPath is null)
        {
            var beside = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? Directory.GetCurrentDirectory(), "platmap-measure.json");
            try
            {
                var probe = Path.Combine(Path.GetDirectoryName(beside)!, ".platmap-write-test");
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                outPath = beside;
            }
            catch { outPath = Path.Combine(Path.GetTempPath(), "platmap-measure.json"); }
        }

        Console.WriteLine("Platmap measure - read only. Nothing on this drive is changed.");
        Console.WriteLine("Root:  " + root);
        Console.WriteLine("Threads: " + threads);
        Console.WriteLine();

        var dirs = new ConcurrentDictionary<string, DirRec>(StringComparer.OrdinalIgnoreCase);
        var denied = new ConcurrentBag<string>();
        var total = Stopwatch.StartNew();

        new Walker(dirs, denied).Run(root, threads);

        total.Stop();
        var seconds = total.Elapsed.TotalSeconds;

        // Subtree sizes: children before parents.
        var ordered = dirs.Values
            .OrderByDescending(d => d.Path.Count(c => c == Path.DirectorySeparatorChar))
            .ThenByDescending(d => d.Path.Length)
            .ToList();

        foreach (var d in ordered)
        {
            if (d.Parent is null) continue;
            if (dirs.TryGetValue(d.Parent, out var p))
                p.FileBytes += d.FileBytes;
        }

        long files = dirs.Values.Sum(d => (long)d.FileCount);
        int dirCount = dirs.Count;
        double perSecond = seconds > 0 ? files / seconds : 0;

        var slowest = dirs.Values
            .Where(d => d.SelfMs > 0)
            .OrderByDescending(d => d.SelfMs)
            .ThenByDescending(d => d.Entries)
            .Take(20)
            .ToList();

        var rootRec = dirs[root];
        long bytes = rootRec.FileBytes;   // subtree total; summing every dir would count subtrees repeatedly
        var topLevel = rootRec.Subdirs
            .Select(p => dirs.TryGetValue(p, out var c) ? c : null)
            .Where(c => c is not null)
            .Select(c => (Name: Path.GetFileName(c!.Path.TrimEnd(Path.DirectorySeparatorChar)), c!.FileBytes))
            .OrderByDescending(t => t.FileBytes)
            .ToList();

        var deniedList = denied.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();

        WriteJson(outPath, root, rootRec, dirs, seconds, files, bytes, dirCount, perSecond, slowest, topLevel, deniedList, threads, true);

        // A small companion file: everything except the tree. This is the one to send back.
        var summaryPath = Path.Combine(Path.GetDirectoryName(outPath) ?? ".", "platmap-summary.json");
        WriteJson(summaryPath, root, rootRec, dirs, seconds, files, bytes, dirCount, perSecond, slowest, topLevel, deniedList, threads, false);

        Console.WriteLine();
        Console.WriteLine("Files      " + files.ToString("N0", CultureInfo.InvariantCulture)
                          + " in " + dirCount.ToString("N0", CultureInfo.InvariantCulture) + " folders");
        Console.WriteLine("Size       " + Units.Human(bytes));
        Console.WriteLine("Time       " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s   ("
                          + perSecond.ToString("N0", CultureInfo.InvariantCulture) + " files/s)");
        Console.WriteLine("Denied     " + deniedList.Count.ToString("N0", CultureInfo.InvariantCulture)
                          + " folders could not be read" + (deniedList.Count > 0 ? " (administrator would add them)" : ""));
        Console.WriteLine("Wrote      " + outPath);
        Console.WriteLine("           " + summaryPath + "   <- send this one back");

        if (slowest.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("Slowest folders (time spent listing them)");
            foreach (var d in slowest.Take(10))
                Console.WriteLine("  " + d.SelfMs.ToString("N0", CultureInfo.InvariantCulture).PadLeft(9) + " ms  "
                                  + d.Entries.ToString("N0", CultureInfo.InvariantCulture).PadLeft(9) + " entries  " + d.Path);
        }

        if (topLevel.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("Largest folders at the top");
            foreach (var t in topLevel.Take(12))
                Console.WriteLine("  " + Units.Human(t.FileBytes).PadLeft(10) + "  " + t.Name);
        }

        Console.WriteLine();
        Console.WriteLine("Send platmap-measure.json back and that is everything we need.");

        if (pause)
        {
            Console.WriteLine();
            Console.Write("Press Enter to close.");
            try { Console.ReadLine(); } catch { }
        }

        return 0;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("platmap-measure [root] [--out file.json] [--threads N] [--pause]");
        Console.WriteLine("Read-only walk of a folder tree. Writes a JSON report. Changes nothing.");
    }

    private static string Fixed(string path)
    {
        if (!IsWindows) return path;
        if (path.Length < 240) return path;
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
        if (path.StartsWith(@"\\", StringComparison.Ordinal)) return @"\\?\UNC\" + path.Substring(2);
        return @"\\?\" + path;
    }

    private sealed class Walker
    {
        private readonly BlockingCollection<string> _queue = new(new ConcurrentStack<string>(), 1 << 20);
        private readonly ConcurrentDictionary<string, DirRec> _dirs;
        private readonly ConcurrentBag<string> _denied;
        private int _active = 1;

        public Walker(ConcurrentDictionary<string, DirRec> dirs, ConcurrentBag<string> denied)
        {
            _dirs = dirs;
            _denied = denied;
        }

        public void Run(string root, int threads)
        {
            _dirs[root] = new DirRec { Path = root, Parent = null };
            _queue.Add(root);

            var workers = new List<Thread>(threads);
            for (int i = 0; i < threads; i++)
            {
                var t = new Thread(Worker) { IsBackground = true, Name = "platmap-walk-" + i };
                workers.Add(t);
                t.Start();
            }
            foreach (var t in workers) t.Join();
        }

        private void Worker()
        {
            while (true)
            {
                string dir;
                try { dir = _queue.Take(); }
                catch (InvalidOperationException) { return; }   // completed, or disposed

                try { ProcessDir(dir); }
                catch (Exception ex)
                {
                    if (_dirs.TryGetValue(dir, out var r)) { r.Denied = true; r.Error = ex.GetType().Name; }
                    _denied.Add(dir);
                }

                if (Interlocked.Decrement(ref _active) == 0 && _queue.Count == 0)
                {
                    try { _queue.CompleteAdding(); } catch (ObjectDisposedException) { }
                    return;
                }
            }
        }

        private void ProcessDir(string dir)
        {
            if (!_dirs.TryGetValue(dir, out var rec))
            {
                rec = new DirRec { Path = dir, Parent = ParentOf(dir) };
                _dirs[dir] = rec;
            }

            var sw = Stopwatch.StartNew();
            long entries = 0;
            try
            {
                var info = new DirectoryInfo(Fixed(dir));
                foreach (var e in info.EnumerateFileSystemInfos())
                {
                    FileAttributes attrs;
                    try { attrs = e.Attributes; } catch { continue; }
                    if ((attrs & FileAttributes.ReparsePoint) != 0) continue;

                    entries++;
                    if ((attrs & FileAttributes.Directory) != 0)
                    {
                        rec.Subdirs.Add(e.FullName);
                    }
                    else
                    {
                        long len = 0;
                        try { len = ((FileInfo)e).Length; } catch { }
                        rec.FileCount++;
                        rec.FileBytes += len;
                        AddTopFile(rec, e.Name, len);
                    }
                }
            }
            catch (UnauthorizedAccessException) { rec.Denied = true; _denied.Add(dir); }
            catch (DirectoryNotFoundException) { rec.Denied = true; _denied.Add(dir); }
            catch (IOException ex) { rec.Denied = true; rec.Error = ex.GetType().Name; _denied.Add(dir); }
            catch (Exception ex) { rec.Denied = true; rec.Error = ex.GetType().Name; _denied.Add(dir); }

            sw.Stop();
            rec.SelfMs = sw.ElapsedMilliseconds;
            rec.Entries = entries;

            foreach (var sub in rec.Subdirs)
            {
                if (_dirs.TryAdd(sub, new DirRec { Path = sub, Parent = dir }))
                {
                    Interlocked.Increment(ref _active);
                    _queue.Add(sub);
                }
            }
        }
    }

    private static void AddTopFile(DirRec rec, string name, long size)
    {
        if (rec.TopFiles.Count < TopFilesPerDir) { rec.TopFiles.Add((name, size)); rec.TopFiles.Sort((a, b) => b.Size.CompareTo(a.Size)); return; }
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

    private static void WriteJson(string outPath, string root, DirRec rootRec,
        ConcurrentDictionary<string, DirRec> dirs, double seconds, long files, long bytes, int dirCount,
        double perSecond, List<DirRec> slowest, List<(string Name, long Bytes)> topLevel, List<string> denied, int threads, bool includeTree)
    {
        var dir = Path.GetDirectoryName(outPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        using var fs = File.Create(outPath);
        using var w = new Utf8JsonWriter(fs, new JsonWriterOptions { Indented = true, MaxDepth = 100000 });

        w.WriteStartObject();
        w.WriteString("tool", "platmap-measure");
        w.WriteNumber("version", 1);
        w.WriteString("generatedAt", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        w.WriteString("os", RuntimeInformation.OSDescription);
        w.WriteString("runtime", RuntimeInformation.FrameworkDescription);
        w.WriteString("root", root);
        w.WriteNumber("threads", threads);
        w.WriteNumber("seconds", Math.Round(seconds, 3));
        w.WriteNumber("files", files);
        w.WriteNumber("folders", dirCount);
        w.WriteNumber("bytes", bytes);
        w.WriteNumber("filesPerSecond", Math.Round(perSecond, 1));
        w.WriteNumber("deniedFolders", denied.Count);

        w.WriteStartArray("deniedSample");
        foreach (var d in denied.Take(50)) w.WriteStringValue(d);
        w.WriteEndArray();

        w.WriteStartArray("slowestFolders");
        foreach (var d in slowest)
        {
            w.WriteStartObject();
            w.WriteString("path", d.Path);
            w.WriteNumber("selfMs", d.SelfMs);
            w.WriteNumber("entries", d.Entries);
            w.WriteNumber("bytes", d.FileBytes);
            w.WriteEndObject();
        }
        w.WriteEndArray();

        w.WriteStartArray("topLevel");
        foreach (var t in topLevel)
        {
            w.WriteStartObject();
            w.WriteString("name", t.Name);
            w.WriteNumber("bytes", t.Bytes);
            w.WriteEndObject();
        }
        w.WriteEndArray();

        if (includeTree)
        {
            w.WritePropertyName("tree");
            WriteNode(w, rootRec, dirs, 0);
        }

        w.WriteEndObject();
        w.Flush();
    }

    private const int MaxChildren = 400;
    private const int MaxDepth = 3000;

    private static void WriteNode(Utf8JsonWriter w, DirRec rec, ConcurrentDictionary<string, DirRec> dirs, int depth)
    {
        w.WriteStartObject();
        w.WriteString("name", rec.Parent is null ? rec.Path : Path.GetFileName(rec.Path.TrimEnd(Path.DirectorySeparatorChar)));
        w.WriteString("path", rec.Path);
        w.WriteNumber("bytes", rec.FileBytes);
        if (rec.Denied) w.WriteBoolean("denied", true);

        if (depth < MaxDepth)
        {
            var kids = new List<(string Name, string Path, long Bytes, DirRec? Dir)>();
            foreach (var sub in rec.Subdirs)
            {
                if (!dirs.TryGetValue(sub, out var c)) continue;
                if (c.FileBytes == 0 && c.Subdirs.Count == 0) continue;
                kids.Add((Path.GetFileName(sub.TrimEnd(Path.DirectorySeparatorChar)), sub, c.FileBytes, c));
            }
            foreach (var f in rec.TopFiles)
                kids.Add((f.Name, Path.Combine(rec.Path, f.Name), f.Size, null));

            kids.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));

            if (kids.Count > 0)
            {
                w.WriteStartArray("children");
                int written = 0;
                foreach (var k in kids)
                {
                    if (written++ >= MaxChildren) break;
                    if (k.Dir is null)
                    {
                        w.WriteStartObject();
                        w.WriteString("name", k.Name);
                        w.WriteString("path", k.Path);
                        w.WriteNumber("bytes", k.Bytes);
                        w.WriteBoolean("file", true);
                        w.WriteEndObject();
                    }
                    else
                    {
                        WriteNode(w, k.Dir, dirs, depth + 1);
                    }
                }
                w.WriteEndArray();
            }
        }

        w.WriteEndObject();
    }

}
