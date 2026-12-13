namespace Platmap.Core;

/// <summary>What to tell the person, and where the thing ended up when it worked.</summary>
public sealed record EditResult(bool Ok, string Sentence, string? NewPath = null);

/// <summary>
/// Renaming and making a folder. Both write the same journal a move does: the intent is
/// on disk and flushed before the file system is touched, so a run killed halfway can be
/// read back and told honestly. Nothing here deletes anything.
/// </summary>
public sealed class Edits
{
    private readonly Journal _journal;

    public Edits(Journal journal) => _journal = journal;

    public EditResult Rename(string path, string newName)
    {
        var full = Path.GetFullPath(path);
        bool isDir = Directory.Exists(full);
        if (!isDir && !File.Exists(full))
            return new EditResult(false, "That file or folder is gone. Nothing was renamed.");

        var problem = Naming.Check(newName, out var said);
        if (problem != NameProblem.None) return new EditResult(false, said + " Nothing was renamed.");

        var parent = Path.GetDirectoryName(full.TrimEnd(Path.DirectorySeparatorChar));
        if (string.IsNullOrEmpty(parent)) return new EditResult(false, "A drive root cannot be renamed.");

        var target = Path.Combine(parent, newName);
        if (string.Equals(target, full, StringComparison.Ordinal))
            return new EditResult(false, "The name has not changed.");

        bool taken = File.Exists(target) || Directory.Exists(target);
        if (taken && !string.Equals(target, full, StringComparison.OrdinalIgnoreCase))
            return new EditResult(false, "There is already something called " + newName + " in that folder. Nothing was renamed.");

        long bytes = 0;
        if (!isDir)
        {
            try { bytes = new FileInfo(full).Length; } catch { }
        }

        var id = NewId();
        _journal.Begin(id, JournalOp.Move, full, target, bytes, "renamed");
        try
        {
            if (isDir) Directory.Move(full, target);
            else File.Move(full, target);
        }
        catch (Exception ex)
        {
            _journal.Finish(id, "failed", ex.Message);
            var (_, sentence) = Failures.Describe(ex, full, past: "renamed", noun: "rename");
            return new EditResult(false, sentence);
        }
        _journal.Finish(id, "done");
        return new EditResult(true, "Renamed " + Path.GetFileName(full) + " to " + newName + ".", target);
    }

    public EditResult NewFolder(string parent, string name)
    {
        var dir = Path.GetFullPath(parent);
        if (!Directory.Exists(dir))
            return new EditResult(false, "That folder is gone. Nothing was created.");

        var problem = Naming.Check(name, out var said);
        if (problem != NameProblem.None) return new EditResult(false, said + " Nothing was created.");

        var target = Path.Combine(dir, name);
        if (File.Exists(target) || Directory.Exists(target))
            return new EditResult(false, "There is already something called " + name + " there. Nothing was created.");

        var id = NewId();
        _journal.Begin(id, JournalOp.Create, null, target, 0, "new folder");
        try
        {
            Directory.CreateDirectory(target);
        }
        catch (Exception ex)
        {
            _journal.Finish(id, "failed", ex.Message);
            var (_, sentence) = Failures.Describe(ex, target, past: "created", noun: "creation");
            return new EditResult(false, sentence);
        }
        _journal.Finish(id, "done");
        return new EditResult(true, "Made the folder " + name + ".", target);
    }

    private static string NewId() =>
        DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N")[..6];
}
