using System.Diagnostics;
using Platmap.Core;

namespace Platmap.Measure;

/// <summary>
/// Experiment, not a shipped feature: how much a "reuse folders whose modified time did
/// not move" pass would save against the full walk, and what it would cost in freshness.
/// </summary>
internal static class Reuse
{
    public static int Run(string root) => Run(root, null);

    public static int Run(string root, string? cachePath)
    {
        Console.WriteLine("root: " + root);
        if (cachePath is not null && File.Exists(cachePath))
            return Check(root, cachePath);

        // Pass A: what the app does today - a full walk that collects every file.
        var sw = Stopwatch.StartNew();
        var scan = Walker.Scan(root, new ScanOptions { CollectFiles = true });
        sw.Stop();
        var fullSeconds = sw.Elapsed.TotalSeconds;

        // The stamps a reuse pass would keep: folder -> (modified ticks, file count, bytes).
        var stamps = new Dictionary<string, (long Ticks, int Files, long Bytes)>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in scan.Files)
        {
            var folder = Path.GetDirectoryName(f.Path);
            if (folder is null) continue;
            if (!stamps.TryGetValue(folder, out var stamp)) stamp = (0, 0, 0);
            stamps[folder] = (stamp.Ticks, stamp.Files + 1, stamp.Bytes + f.Bytes);
        }
        foreach (var folder in stamps.Keys.ToList())
        {
            var ticks = Directory.GetLastWriteTimeUtc(folder).Ticks;
            var value = stamps[folder];
            stamps[folder] = (ticks, value.Files, value.Bytes);
        }

        // Pass B: directories only. One enumeration, reading each folder's modified time
        // from the entry itself, and reusing the saved file list for folders that did not move.
        sw.Restart();
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = 0,
            ReturnSpecialDirectories = false,
        };
        int dirs = 0, unchanged = 0, changed = 0, reusedFiles = 0, reReadFiles = 0;
        var reRead = new List<string>();
        foreach (var dir in new DirectoryInfo(root).EnumerateDirectories("*", options))
        {
            dirs++;
            if (stamps.TryGetValue(dir.FullName, out var stamp) && stamp.Ticks == dir.LastWriteTimeUtc.Ticks)
            {
                unchanged++;
                reusedFiles += stamp.Files;
                continue;
            }
            changed++;
            if (reRead.Count < 5) reRead.Add(dir.FullName);
            foreach (var _ in Directory.EnumerateFiles(dir.FullName)) reReadFiles++;
        }
        sw.Stop();
        var reuseSeconds = sw.Elapsed.TotalSeconds;

        Console.WriteLine($"full walk:      {fullSeconds:0.000} s for {scan.FileCount:N0} files in {stamps.Count:N0} folders");
        Console.WriteLine($"reuse pass:     {reuseSeconds:0.000} s for {dirs:N0} folders ({unchanged:N0} unchanged, {changed:N0} changed)");
        Console.WriteLine($"files reused:   {reusedFiles:N0}; files re-read: {reReadFiles:N0}");
        Console.WriteLine($"speed-up:       {(reuseSeconds > 0 ? fullSeconds / reuseSeconds : 0):0.0}x");
        foreach (var path in reRead) Console.WriteLine("  re-read: " + path);

        if (cachePath is not null)
        {
            File.WriteAllLines(cachePath, stamps.Select(kv => kv.Key + "\t" + kv.Value.Ticks + "\t" + kv.Value.Files + "\t" + kv.Value.Bytes));
            Console.WriteLine("stamps saved: " + cachePath + " (" + stamps.Count + " folders)");
        }
        return 0;
    }

    /// <summary>Runs only the reuse pass against saved stamps, and says what it would report.</summary>
    private static int Check(string root, string cachePath)
    {
        var stamps = new Dictionary<string, (long Ticks, int Files, long Bytes)>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in File.ReadAllLines(cachePath))
        {
            var parts = line.Split('\t');
            if (parts.Length < 4) continue;
            stamps[parts[0]] = (long.Parse(parts[1]), int.Parse(parts[2]), long.Parse(parts[3]));
        }

        var sw = Stopwatch.StartNew();
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };
        int dirs = 0, unchanged = 0, changed = 0;
        long reusedFiles = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in new DirectoryInfo(root).EnumerateDirectories("*", options))
        {
            dirs++;
            seen.Add(dir.FullName);
            if (stamps.TryGetValue(dir.FullName, out var stamp) && stamp.Ticks == dir.LastWriteTimeUtc.Ticks) { unchanged++; reusedFiles += stamp.Files; }
            else { changed++; Console.WriteLine("  changed: " + dir.FullName); }
        }
        sw.Stop();
        var missing = stamps.Keys.Where(k => !seen.Contains(k)).ToList();
        Console.WriteLine($"reuse check:  {sw.Elapsed.TotalSeconds:0.000} s, {dirs:N0} folders, {unchanged:N0} unchanged, {changed:N0} changed, {reusedFiles:N0} files taken from the saved list");
        Console.WriteLine($"vanished:     {missing.Count} saved folders no longer exist");
        foreach (var path in missing.Take(5)) Console.WriteLine("  gone: " + path);
        return 0;
    }
}
