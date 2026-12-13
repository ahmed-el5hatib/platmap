using Platmap.Core;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Platmap.App;

// Platmap, the desktop build: one process that reads the disk with the core and
// serves the interface on loopback. Nothing here writes except through the bin.
internal static class Program
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static string _root = "";
    private static string _uiDir = "";
    private static ScanResult? _scan;
    private static DupesResult? _dupes;
    private static readonly object Gate = new();

    private static int Main(string[] args)
    {
        _root = Path.GetFullPath(args.FirstOrDefault(a => !a.StartsWith("--")) ?? (OperatingSystem.IsWindows() ? (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:") + "\\" : "/"));
        if (OperatingSystem.IsWindows() && _root.Length == 2 && _root[1] == ':') _root += "\\";
        if (!Directory.Exists(_root)) { Console.Error.WriteLine("Not a folder: " + _root); return 2; }

        _uiDir = Path.Combine(AppContext.BaseDirectory, "ui");
        if (!Directory.Exists(_uiDir)) { Console.Error.WriteLine("ui folder missing next to the executable"); return 2; }

        int port = FreePort();
        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();

        Console.WriteLine("Platmap");
        Console.WriteLine("Folder: " + _root);
        Console.WriteLine("Address: http://127.0.0.1:" + port + "/");
        Console.WriteLine("Reading the disk in the background; the window opens now and fills in.");

        var scanThread = new Thread(() =>
        {
            var sw = Stopwatch.StartNew();
            var scan = Walker.Scan(_root, new ScanOptions { CollectFiles = true });
            lock (Gate) _scan = scan;
            Console.WriteLine($"Scan: {scan.FileCount:N0} files, {Units.Human(scan.Root.Bytes)} in {scan.Seconds:0.00} s ({scan.FilesPerSecond:N0} files/s), {scan.Denied.Count} folders unreadable");
        }) { IsBackground = true };
        scanThread.Start();

        var url = $"http://127.0.0.1:{port}/";
        try
        {
            if (OperatingSystem.IsWindows()) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            else Process.Start("xdg-open", url);
        }
        catch { }

        Console.WriteLine("Close this window to stop Platmap.");
        while (listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = listener.GetContext(); }
            catch { break; }
            ThreadPool.QueueUserWorkItem(_ => Handle(ctx));
        }
        return 0;
    }

    private static int FreePort()
    {
        var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private static void Handle(HttpListenerContext ctx)
    {
        try
        {
            var path = ctx.Request.Url!.AbsolutePath;
            var q = System.Web.HttpUtility.ParseQueryString(ctx.Request.Url.Query);
            if (path.StartsWith("/api/")) { Api(ctx, path, q); return; }
            var file = path == "/" ? "index.html" : path.TrimStart('/');
            var full = Path.Combine(_uiDir, file);
            if (!System.IO.File.Exists(full)) { ctx.Response.StatusCode = 404; ctx.Response.Close(); return; }
            var bytes = System.IO.File.ReadAllBytes(full);
            ctx.Response.ContentType = file.EndsWith(".css") ? "text/css" : file.EndsWith(".html") ? "text/html" : "application/octet-stream";
            ctx.Response.ContentLength64 = bytes.Length;
            ctx.Response.OutputStream.Write(bytes);
            ctx.Response.Close();
        }
        catch (Exception ex)
        {
            try { Write(ctx, new { error = ex.Message }, 500); } catch { }
        }
    }

    private static void Api(HttpListenerContext ctx, string path, System.Collections.Specialized.NameValueCollection q)
    {
        var root = q["root"] is { Length: > 0 } r ? Path.GetFullPath(r) : _root;

        switch (path)
        {
            case "/api/tree":
            {
                ScanResult? scan;
                lock (Gate) scan = _scan;
                if (scan is null) { Write(ctx, new { state = "empty" }); return; }
                Write(ctx, new { state = "done", root = _root, stats = new { files = scan.FileCount, seconds = Math.Round(scan.Seconds, 2), denied = scan.Denied }, tree = ToWire(scan.Root) });
                return;
            }
            case "/api/list":
            {
                var dir = q["path"] ?? _root;
                Write(ctx, Listing(dir));
                return;
            }
            case "/api/duplicates":
            {
                DupesResult? dupes;
                lock (Gate) dupes = _dupes;
                if (q["refresh"] == "1" || dupes is null)
                {
                    dupes = DuplicateFinder.Find(root, new DupesOptions { Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.Combine(root, ".platmap-bin") } });
                    lock (Gate) _dupes = dupes;
                }
                Write(ctx, new
                {
                    state = "done",
                    root,
                    wasted = dupes.Wasted,
                    totalGroups = dupes.TotalGroups,
                    filesScanned = dupes.FilesScanned,
                    hashed = dupes.Hashed,
                    seconds = Math.Round(dupes.Seconds, 2),
                    truncated = dupes.Truncated,
                    groups = dupes.Groups.Select(g => new { size = g.Bytes, hash = g.Hash, exact = g.Exact, paths = g.Paths }),
                });
                return;
            }
            case "/api/cleanup/plan":
            {
                DupesResult? dupes;
                lock (Gate) dupes = _dupes;
                dupes ??= DuplicateFinder.Find(root, new DupesOptions { Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.Combine(root, ".platmap-bin") } });
                lock (Gate) _dupes = dupes;
                var plan = CleanupPlan.FromDuplicates(dupes);
                _pending = plan;
                ScanResult? scan; lock (Gate) scan = _scan;
                Write(ctx, new
                {
                    root,
                    scanned = new { files = scan?.FileCount ?? 0, folders = scan?.Folders ?? 0, bytes = scan?.Root.Bytes ?? 0, seconds = Math.Round(scan?.Seconds ?? 0, 2) },
                    duplicateGroups = dupes.TotalGroups,
                    wasted = dupes.Wasted,
                    actionable = plan.Items.Count,
                    bytes = plan.Bytes,
                    items = plan.Items.Select(i => new { path = i.Path, bytes = i.Expected.Bytes, reason = i.Reason, id = i.SuggestionId }),
                    skipped = plan.Skipped,
                });
                return;
            }
            case "/api/cleanup/apply":
            {
                var plan = _pending;
                if (plan is null) { Write(ctx, new { error = "review the plan first" }, 400); return; }
                var bin = new Bin(root);
                var outcomes = bin.Execute(plan);
                _pending = null;
                lock (Gate) _dupes = null;
                Write(ctx, new
                {
                    moved = outcomes.Where(o => o.Moved).Select(o => new { path = o.Path, entry = o.Entry!.Id, bytes = o.Entry.Bytes }),
                    refused = outcomes.Where(o => !o.Moved).Select(o => new { path = o.Path, reason = o.Reason }),
                    bytes = outcomes.Where(o => o.Moved).Sum(o => o.Entry!.Bytes),
                });
                return;
            }
            case "/api/bin":
            {
                var bin = new Bin(root);
                bin.Recover();
                var entries = bin.Entries();
                Write(ctx, new
                {
                    entries = entries.Select(e => new { id = e.Id, original = e.OriginalPath, bytes = e.Bytes, movedAt = e.MovedAt, reason = e.Reason, isDirectory = e.IsDirectory }),
                    bytes = entries.Sum(e => e.Bytes),
                });
                return;
            }
            case "/api/bin/restore":
            {
                var id = q["id"];
                if (string.IsNullOrEmpty(id)) { Write(ctx, new { error = "id required" }, 400); return; }
                try
                {
                    var bin = new Bin(root);
                    var entry = bin.Restore(id);
                    Write(ctx, new { restored = entry.OriginalPath, bytes = entry.Bytes });
                }
                catch (Exception ex) { Write(ctx, new { error = ex.Message }, 409); }
                return;
            }
            default:
                Write(ctx, new { error = "unknown endpoint" }, 404);
                return;
        }
    }

    private static CleanupPlan? _pending;

    private static object ToWire(Node node, int depth = 0)
    {
        var children = depth < 8 ? node.Children.Select(c => ToWire(c, depth + 1)).ToArray() : Array.Empty<object>();
        return new { name = node.Name, path = node.Path, size = node.Bytes, denied = node.Denied, children };
    }

    private static object Listing(string dir)
    {
        var entries = new List<object>();
        try
        {
            foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos())
            {
                bool isDir = (e.Attributes & FileAttributes.Directory) != 0;
                long size = 0;
                int items = 0;
                if (!isDir) { try { size = ((FileInfo)e).Length; } catch { } }
                else
                {
                    try
                    {
                        var sub = new DirectoryInfo(e.FullName);
                        items = sub.EnumerateFileSystemInfos().Count();
                        size = SubtreeBytes(e.FullName, 2);
                    }
                    catch { }
                }
                entries.Add(new { name = e.Name, path = e.FullName, kind = isDir ? "dir" : "file", size, items, mtime = e.LastWriteTimeUtc });
            }
        }
        catch (Exception ex) { return new { error = ex.Message, path = dir }; }
        return new { path = dir, count = entries.Count, entries };
    }

    private static long SubtreeBytes(string dir, int depth)
    {
        if (depth < 0) return 0;
        long total = 0;
        try
        {
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles()) { try { total += f.Length; } catch { } }
            foreach (var d in new DirectoryInfo(dir).EnumerateDirectories()) total += SubtreeBytes(d.FullName, depth - 1);
        }
        catch { }
        return total;
    }

    private static void Write(HttpListenerContext ctx, object payload, int status = 200)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, Json));
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/json";
        ctx.Response.ContentLength64 = bytes.Length;
        ctx.Response.OutputStream.Write(bytes);
        ctx.Response.Close();
    }
}
