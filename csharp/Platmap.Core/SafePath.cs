namespace Platmap.Core;

/// <summary>
/// Windows junctions and symlinks can make one folder look like two, which turns a
/// duplicate pair into a self-delete. Every path that cleanup touches is checked
/// here first: the path itself, and every folder above it.
/// </summary>
public static class SafePath
{
    public static string Real(string path)
    {
        var full = Path.GetFullPath(path);
        try
        {
            if (File.Exists(full))
            {
                var target = File.ResolveLinkTarget(full, returnFinalTarget: true);
                if (target is not null) return Path.GetFullPath(target.FullName);
            }
            else if (Directory.Exists(full))
            {
                var target = Directory.ResolveLinkTarget(full, returnFinalTarget: true);
                if (target is not null) return Path.GetFullPath(target.FullName);
            }
        }
        catch (IOException) { }
        return full;
    }

    /// <summary>Throws when the path, or any folder above it, is a link or a junction.</summary>
    public static void RefuseIfLinked(string path)
    {
        var full = Path.GetFullPath(path);
        var current = full;
        while (!string.IsNullOrEmpty(current))
        {
            FileAttributes attrs;
            try { attrs = File.GetAttributes(current); }
            catch (FileNotFoundException) { current = Path.GetDirectoryName(current); continue; }
            catch (DirectoryNotFoundException) { current = Path.GetDirectoryName(current); continue; }

            if ((attrs & FileAttributes.ReparsePoint) != 0)
            {
                var target = Real(current);
                throw new InvalidOperationException(
                    $"refusing to touch {full}: {current} is a link or junction pointing at {target}. " +
                    "Cleanup only acts on real paths.");
            }
            current = Path.GetDirectoryName(current);
        }
    }

    public static bool IsLinked(string path)
    {
        try { RefuseIfLinked(path); return false; }
        catch (InvalidOperationException) { return true; }
    }
}

/// <summary>What a file looked like when it was chosen, so it can be checked again before it is touched.</summary>
public sealed record FileExpectation(long Bytes, DateTimeOffset Modified, string Hash);

public static class Hashing
{
    public static string File(string path, long limit = long.MaxValue)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16, FileOptions.SequentialScan);
        using var sha = System.Security.Cryptography.SHA256.Create();
        var buffer = new byte[1 << 16];
        long read = 0;
        while (read < limit)
        {
            int want = (int)Math.Min(buffer.Length, limit - read);
            int got = stream.Read(buffer, 0, want);
            if (got <= 0) break;
            sha.TransformBlock(buffer, 0, got, null, 0);
            read += got;
        }
        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha.Hash!);
    }

    /// <summary>Reads the file again, now, and refuses if it is not the file that was chosen.</summary>
    public static FileExpectation Recheck(string path, FileExpectation? expected = null)
    {
        SafePath.RefuseIfLinked(path);
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("the file is gone: " + path, path);
        var hash = File(path);
        var now = new FileExpectation(info.Length, info.LastWriteTimeUtc, hash);

        if (expected is not null)
        {
            if (now.Bytes != expected.Bytes)
                throw new InvalidOperationException($"refusing: {path} is now {now.Bytes} bytes, it was {expected.Bytes} when it was chosen");
            if (now.Modified != expected.Modified)
                throw new InvalidOperationException($"refusing: {path} was modified at {now.Modified:u}, it was {expected.Modified:u} when it was chosen");
            if (!string.Equals(now.Hash, expected.Hash, StringComparison.Ordinal))
                throw new InvalidOperationException($"refusing: the content of {path} changed since it was chosen");
        }
        return now;
    }
}
