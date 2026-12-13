using System.Text;

namespace Platmap.Core;

/// <summary>
/// The scanned tree, saved next to the index so the map can be drawn on the next start
/// without reading the drive first. What comes back is exactly what the walk produced:
/// names, sizes, item counts, modified times, and which folders were refused.
/// </summary>
public static class TreeStore
{
    private const int Magic = 0x504D5452;   // PMTR
    private const int Version = 1;

    public static string Folder => Path.Combine(Settings.Folder, "tree");

    public static string PathFor(string root)
    {
        var normal = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (normal.Length == 0) normal = root;
        var bytes = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(normal.ToLowerInvariant()));
        return Path.Combine(Folder, Convert.ToHexString(bytes)[..16].ToLowerInvariant() + ".tree");
    }

    public static long Save(ScanResult scan)
    {
        var path = PathFor(scan.Root.Path);
        Directory.CreateDirectory(Folder);
        var temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: false))
        {
            writer.Write(Magic);
            writer.Write(Version);
            writer.Write(DateTimeOffset.UtcNow.UtcTicks);
            writer.Write(scan.Root.Path);
            writer.Write(scan.FileCount);
            writer.Write(scan.Folders);
            writer.Write(scan.Denied.Count);
            foreach (var denied in scan.Denied) writer.Write(denied);
            WriteNode(writer, scan.Root);
        }
        File.Move(temp, path, overwrite: true);
        return new FileInfo(path).Length;
    }

    /// <summary>A saved tree for this folder, or null. A missing or damaged file is not an error.</summary>
    public static ScanResult? TryLoad(string root)
    {
        var path = PathFor(root);
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: false);
            if (reader.ReadInt32() != Magic || reader.ReadInt32() != Version) return null;
            var builtAt = new DateTimeOffset(reader.ReadInt64(), TimeSpan.Zero);
            var savedRoot = reader.ReadString();
            if (!string.Equals(savedRoot.TrimEnd(Path.DirectorySeparatorChar), root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                return null;
            var files = reader.ReadInt64();
            var folders = reader.ReadInt64();
            var deniedCount = reader.ReadInt32();
            var denied = new List<string>(deniedCount);
            for (int i = 0; i < deniedCount; i++) denied.Add(reader.ReadString());
            var tree = ReadNode(reader, "");
            tree.Path = savedRoot;
            FixPaths(tree);
            return new ScanResult
            {
                Root = tree,
                FileCount = files,
                Folders = folders,
                Denied = denied,
                Seconds = 0,
                FilesCollected = false,
                FromCacheAt = builtAt,
            };
        }
        catch
        {
            return null;
        }
    }

    public static void Forget(string root)
    {
        try { File.Delete(PathFor(root)); } catch { }
    }

    private static void WriteNode(BinaryWriter writer, Node node)
    {
        writer.Write(node.Name);
        writer.Write(node.IsFile);
        writer.Write(node.Denied);
        writer.Write(node.Bytes);
        writer.Write(node.ItemCount);
        writer.Write(node.Modified?.UtcTicks ?? 0L);
        writer.Write(node.Children.Count);
        foreach (var child in node.Children) WriteNode(writer, child);
    }

    private static Node ReadNode(BinaryReader reader, string parentPath)
    {
        var name = reader.ReadString();
        var isFile = reader.ReadBoolean();
        var denied = reader.ReadBoolean();
        var bytes = reader.ReadInt64();
        var items = reader.ReadInt32();
        var modifiedTicks = reader.ReadInt64();
        var childCount = reader.ReadInt32();
        var path = parentPath.Length == 0 ? name : Path.Combine(parentPath, name);
        var node = new Node
        {
            Name = name,
            Path = path,
            IsFile = isFile,
            Bytes = bytes,
            Denied = denied,
            ItemCount = items,
            Modified = modifiedTicks == 0 ? null : new DateTimeOffset(modifiedTicks, TimeSpan.Zero),
        };
        for (int i = 0; i < childCount; i++) node.Children.Add(ReadNode(reader, path));
        return node;
    }

    /// <summary>Rebuilds every path from the root, so a tree moved with its drive still reads right.</summary>
    private static void FixPaths(Node node)
    {
        foreach (var child in node.Children)
        {
            child.Path = Path.Combine(node.Path, child.Name);
            FixPaths(child);
        }
    }
}
