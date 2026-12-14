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

    /// <summary>
    /// Puts a file or a folder into another folder. Same journal as a rename: the intent
    /// is written and flushed before the file system is touched. A name that is already
    /// there stops it, and nothing is overwritten.
    /// </summary>
    public EditResult MoveTo(string path, string destinationFolder, string? reason = null)
        => Transfer(path, destinationFolder, copy: false, reason ?? "moved");

    /// <summary>
    /// Copies a file or a whole folder into another folder. The original is never touched,
    /// and a name that is already there stops it.
    /// </summary>
    public EditResult CopyTo(string path, string destinationFolder, string? reason = null)
        => Transfer(path, destinationFolder, copy: true, reason ?? "copied");

    private EditResult Transfer(string path, string destinationFolder, bool copy, string reason)
    {
        var source = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
        var into = Path.GetFullPath(destinationFolder);
        bool isDir = Directory.Exists(source);
        if (!isDir && !File.Exists(source))
            return new EditResult(false, "That file or folder is gone. Nothing was " + Past(copy) + ".");

        if (!Directory.Exists(into))
            return new EditResult(false, "The folder it was going into is gone. Nothing was " + Past(copy) + ".");

        var name = Path.GetFileName(source);
        var parent = Path.GetDirectoryName(source);
        if (parent is not null && string.Equals(Path.GetFullPath(parent), into, StringComparison.Ordinal))
            return new EditResult(false, "It is already in " + into + ". Nothing was " + Past(copy) + ".");

        if (isDir && SuggestionEngine.Under(into, source))
            return new EditResult(false, "A folder cannot be put inside itself. Nothing was " + Past(copy) + ".");

        var target = Path.Combine(into, name);
        if (File.Exists(target) || Directory.Exists(target))
            return new EditResult(false, Path.GetFileName(into) + " already has something called " + name + ". Nothing was " + Past(copy) + ".");

        long bytes = SizeOf(source, isDir);
        var id = NewId();
        _journal.Begin(id, copy ? JournalOp.Create : JournalOp.Move, source, target, bytes, reason);
        try
        {
            if (copy)
            {
                if (isDir) CopyFolder(source, target);
                else File.Copy(source, target);
            }
            else
            {
                if (isDir) Directory.Move(source, target);
                else File.Move(source, target);
            }
        }
        catch (Exception ex)
        {
            _journal.Finish(id, "failed", ex.Message);
            var (_, sentence) = Failures.Describe(ex, source, past: Past(copy), noun: copy ? "copy" : "move");
            return new EditResult(false, sentence);
        }
        _journal.Finish(id, "done");
        return new EditResult(true, (copy ? "Copied " : "Moved ") + name + " into " + Path.GetFileName(into) + ".", target);
    }

    private static string Past(bool copy) => copy ? "copied" : "moved";

    internal static long SizeOf(string path, bool isDir)
    {
        try
        {
            if (!isDir) return new FileInfo(path).Length;
            long total = 0;
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                try { total += new FileInfo(file).Length; } catch { }
            }
            return total;
        }
        catch { return 0; }
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var dir in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, dir)));
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: false);
        }
    }

    private static string NewId() =>
        DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N")[..6];
}
