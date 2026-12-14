using System.Text.Json;
using System.Text.Json.Serialization;

namespace Platmap.Core;

public sealed record BinEntry(
    string Id,
    string OriginalPath,
    string BinPath,
    long Bytes,
    DateTimeOffset MovedAt,
    string? Reason,
    bool IsDirectory);

public sealed class BinOptions
{
    /// <summary>Folder created inside the scanned root. Must be on the same volume, because the move is a rename.</summary>
    public string BinFolderName { get; init; } = Bin.DefaultFolderName;

    /// <summary>Paths the bin is allowed to move things out of. Empty means the root it was created with.</summary>
    public IReadOnlyList<string> AllowedRoots { get; init; } = Array.Empty<string>();
}

/// <summary>
/// The app's own recycle bin. A file is moved here, not deleted, and every move is
/// journalled before it happens. Nothing leaves this class without a record.
/// </summary>
public sealed class Bin
{
    /// <summary>
    /// The folder the app keeps its bin in. It is the app's own bookkeeping, so the walk, the
    /// search index, the folder list and the second pane all leave it out: a file moved to the
    /// bin must not turn up again in search, and the folder must not look like one of the
    /// person's own. Cleanup reads it directly.
    /// </summary>
    public const string DefaultFolderName = ".platmap-bin";

    /// <summary>True when this name is the app's own bin folder.</summary>
    public static bool IsOwnFolderName(string? name) =>
        !string.IsNullOrEmpty(name) && string.Equals(name, DefaultFolderName, StringComparison.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _root;
    private readonly BinOptions _options;

    public Bin(string root, BinOptions? options = null)
    {
        _root = Path.GetFullPath(root);
        _options = options ?? new BinOptions();
        BinPath = Path.Combine(_root, _options.BinFolderName);
        Directory.CreateDirectory(BinPath);
        Journal = new Journal(Path.Combine(BinPath, "journal.jsonl"));
    }

    /// <summary>
    /// Opens the bin, or explains why it cannot be opened instead of throwing. The bin
    /// lives inside the scanned folder, so a folder the app may not write to (a drive
    /// root without administrator, a read-only folder) has to be a sentence, not a crash.
    /// </summary>
    public static bool TryOpen(string root, out Bin? bin, out string? problem, BinOptions? options = null)
    {
        try
        {
            bin = new Bin(root, options);
            problem = null;
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or NotSupportedException)
        {
            bin = null;
            problem = Failures.Describe(ex, Path.Combine(Path.GetFullPath(root), (options ?? new BinOptions()).BinFolderName)).Sentence;
            return false;
        }
    }

    public string BinPath { get; }
    public Journal Journal { get; }

    public BinEntry Move(string path, string? reason = null)
    {
        var full = Path.GetFullPath(path);
        if (!File.Exists(full) && !Directory.Exists(full))
            throw new FileNotFoundException("nothing to move at " + full, full);
        if (SuggestionEngine.Under(full, BinPath))
            throw new InvalidOperationException("that is already in the bin");
        if (!IsAllowed(full))
            throw new InvalidOperationException("outside the folders this bin may touch: " + full);
        SafePath.RefuseIfLinked(full);

        var sourceRoot = Path.GetPathRoot(full);
        var binRoot = Path.GetPathRoot(BinPath);
        if (!string.Equals(sourceRoot, binRoot, StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("the bin is on a different drive from the file; a move there would be a copy, which is not safe to interrupt");

        bool isDir = Directory.Exists(full);
        long bytes = isDir ? SizeOf(full) : new FileInfo(full).Length;
        var id = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N")[..6];
        var entryDir = Path.Combine(BinPath, id);
        Directory.CreateDirectory(entryDir);
        var destination = Path.Combine(entryDir, Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar)));

        var entry = new BinEntry(id, full, destination, bytes, DateTimeOffset.UtcNow, reason, isDir);
        WriteEntry(entryDir, entry);

        Journal.Begin(id, JournalOp.Move, full, destination, bytes, reason);
        try
        {
            if (isDir) Directory.Move(full, destination);
            else File.Move(full, destination, overwrite: false);
        }
        catch (Exception ex)
        {
            Journal.Finish(id, "failed", ex.Message);
            try { Directory.Delete(entryDir, true); } catch { }
            throw;
        }
        Journal.Finish(id, "done");
        return entry;
    }

    public BinEntry Restore(string id)
    {
        var entry = ReadEntry(id) ?? throw new InvalidOperationException("no such bin entry: " + id);
        if (File.Exists(entry.OriginalPath) || Directory.Exists(entry.OriginalPath))
        {
            var existing = File.Exists(entry.OriginalPath) ? "a file" : "a folder";
            throw new InvalidOperationException(
                $"refusing to restore: {existing} already exists at {entry.OriginalPath}. " +
                "It was left untouched. Move it aside and restore again.");
        }
        var parentDir = Path.GetDirectoryName(entry.OriginalPath);
        if (!string.IsNullOrEmpty(parentDir) && File.Exists(parentDir))
            throw new InvalidOperationException("refusing to restore: " + parentDir + " is a file, not a folder");

        Journal.Begin(id + "-restore", JournalOp.Restore, entry.BinPath, entry.OriginalPath, entry.Bytes, "restore");
        try
        {
            var parent = Path.GetDirectoryName(entry.OriginalPath);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            if (entry.IsDirectory) Directory.Move(entry.BinPath, entry.OriginalPath);
            else File.Move(entry.BinPath, entry.OriginalPath, overwrite: false);
        }
        catch (Exception ex)
        {
            Journal.Finish(id + "-restore", "failed", ex.Message);
            throw;
        }
        Journal.Finish(id + "-restore", "done");
        try { Directory.Delete(Path.Combine(BinPath, id), true); } catch { }
        return entry;
    }

    /// <summary>
    /// Runs a cleanup plan: re-checks every file against what was chosen, then moves
    /// the ones that still match into the bin. A file that changed is left alone and
    /// reported. Nothing here decides on its own; the plan came from a confirmation.
    /// </summary>
    public IReadOnlyList<MoveOutcome> Execute(CleanupPlan plan, string? reason = null)
    {
        var outcomes = new List<MoveOutcome>();
        foreach (var item in plan.Items)
        {
            try
            {
                Hashing.Recheck(item.Path, item.Expected);
                var entry = Move(item.Path, reason ?? item.Reason);
                outcomes.Add(new MoveOutcome(item.Path, true, null, entry));
            }
            catch (Exception ex) when (ex is InvalidOperationException or FileNotFoundException
                                        or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                outcomes.Add(new MoveOutcome(item.Path, false, Failures.Describe(ex, item.Path).Sentence, null));
            }
        }
        return outcomes;
    }

    /// <summary>Permanently removes everything in the bin. This is the only destructive call in the app.</summary>
    public int Empty()
    {
        int purged = 0;
        foreach (var entry in Entries())
        {
            var dir = Path.Combine(BinPath, entry.Id);
            Journal.Begin(entry.Id + "-purge", JournalOp.Purge, dir, null, entry.Bytes, "empty bin");
            try
            {
                Directory.Delete(dir, true);
                Journal.Finish(entry.Id + "-purge", "done");
                purged++;
            }
            catch (Exception ex)
            {
                Journal.Finish(entry.Id + "-purge", "failed", ex.Message);
            }
        }
        return purged;
    }

    public IReadOnlyList<BinEntry> Entries()
    {
        var list = new List<BinEntry>();
        if (!Directory.Exists(BinPath)) return list;
        foreach (var dir in Directory.GetDirectories(BinPath))
        {
            var entry = ReadEntry(Path.GetFileName(dir));
            if (entry is not null) list.Add(entry);
        }
        list.Sort((a, b) => b.MovedAt.CompareTo(a.MovedAt));
        return list;
    }

    /// <summary>Reads back whatever a killed run left, and reports it honestly.</summary>
    public IReadOnlyList<RecoveryFinding> Recover()
    {
        var findings = Journal.Recover().ToList();
        if (!Directory.Exists(BinPath)) return findings;

        foreach (var dir in Directory.GetDirectories(BinPath))
        {
            var id = Path.GetFileName(dir);
            var entry = ReadEntry(id);
            if (entry is null) continue;

            var last = Journal.Records.LastOrDefault(r => r.Id == id && r.Op == JournalOp.Move);
            bool payloadExists = File.Exists(entry.BinPath) || Directory.Exists(entry.BinPath);

            if (!payloadExists && last?.State == "done")
            {
                findings.Add(new RecoveryFinding(id, JournalOp.Move, entry.OriginalPath, entry.BinPath, "lost",
                    "the journal says the move finished but the file is not in the bin"));
            }
            else if (!payloadExists)
            {
                // The intent was written and the run died before the move: nothing happened, so drop the empty entry.
                try { Directory.Delete(dir, true); } catch { }
                findings.Add(new RecoveryFinding(id, JournalOp.Move, entry.OriginalPath, entry.BinPath, "not-started",
                    "the move never happened; the entry was empty and has been removed"));
            }
        }
        return findings;
    }

    private bool IsAllowed(string path)
    {
        if (_options.AllowedRoots.Count == 0) return SuggestionEngine.Under(path, _root);
        return _options.AllowedRoots.Any(r => SuggestionEngine.Under(path, r));
    }

    private static long SizeOf(string dir)
    {
        long total = 0;
        foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            try { total += new FileInfo(file).Length; } catch { }
        }
        return total;
    }

    private static void WriteEntry(string entryDir, BinEntry entry)
    {
        var path = Path.Combine(entryDir, "entry.json");
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(entry, Json);
        fs.Write(bytes, 0, bytes.Length);
        fs.Flush(true);
    }

    private BinEntry? ReadEntry(string id)
    {
        var path = Path.Combine(BinPath, id, "entry.json");
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<BinEntry>(File.ReadAllText(path), Json); }
        catch (JsonException) { return null; }
    }
}
