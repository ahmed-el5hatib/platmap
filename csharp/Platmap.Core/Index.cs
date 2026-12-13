using System.Text;

namespace Platmap.Core;

public sealed record SearchHit(string Path, long Bytes, DateTimeOffset Modified, int Score, string Why);

public sealed class IndexStats
{
    public int Files { get; init; }
    public long Bytes { get; init; }
    public double BuildSeconds { get; init; }
    public double FilesPerSecond => BuildSeconds > 0 ? Files / BuildSeconds : 0;
    public long IndexBytes { get; init; }
}

/// <summary>
/// A searchable index of every file on a tree: name, folder, size and modified
/// time. Held in memory, saved to one file, loaded back without a rescan.
///
/// Search is deliberately literal rather than clever: every word you type has to
/// appear somewhere, and a match in the name beats a match in the folder path.
/// </summary>
public sealed class FileIndex
{
    private string[] _paths = Array.Empty<string>();
    private string[] _names = Array.Empty<string>();
    private string[] _folders = Array.Empty<string>();
    private string[] _lowerNames = Array.Empty<string>();
    private string[] _lowerPaths = Array.Empty<string>();
    private long[] _bytes = Array.Empty<long>();
    private long[] _modified = Array.Empty<long>();

    public int Count => _paths.Length;
    public long TotalBytes { get; private set; }
    public string Root { get; private set; } = "";

    public static FileIndex Build(ScanResult scan)
    {
        var started = DateTime.UtcNow;
        var index = new FileIndex { Root = scan.Root.Path };
        var n = scan.Files.Count;
        index._paths = new string[n];
        index._names = new string[n];
        index._folders = new string[n];
        index._lowerNames = new string[n];
        index._lowerPaths = new string[n];
        index._bytes = new long[n];
        index._modified = new long[n];

        long total = 0;
        for (int i = 0; i < n; i++)
        {
            var f = scan.Files[i];
            var name = Path.GetFileName(f.Path);
            index._paths[i] = f.Path;
            index._names[i] = name;
            index._folders[i] = Path.GetDirectoryName(f.Path) ?? "";
            index._lowerNames[i] = name.ToLowerInvariant();
            index._lowerPaths[i] = f.Path.ToLowerInvariant();
            index._bytes[i] = f.Bytes;
            index._modified[i] = f.Modified.UtcTicks;
            total += f.Bytes;
        }
        index.TotalBytes = total;
        index.BuildSeconds = (DateTime.UtcNow - started).TotalSeconds;
        return index;
    }

    public double BuildSeconds { get; private set; }

    public IndexStats Stats => new()
    {
        Files = Count,
        Bytes = TotalBytes,
        BuildSeconds = BuildSeconds,
        IndexBytes = EstimateBytes(),
    };

    private long EstimateBytes()
    {
        long size = 0;
        for (int i = 0; i < Count; i++)
            size += (_paths[i].Length + _names[i].Length + _folders[i].Length + _lowerNames[i].Length + _lowerPaths[i].Length) * 2L + 24;
        return size;
    }

    public IReadOnlyList<SearchHit> Search(string query, int limit = 50)
    {
        var tokens = (query ?? "").ToLowerInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0) return Array.Empty<SearchHit>();

        var hits = new List<SearchHit>(Math.Min(limit * 8, 512));
        for (int i = 0; i < Count; i++)
        {
            var name = _lowerNames[i];
            var path = _lowerPaths[i];
            int score = 0;
            string? why = null;

            bool all = true, nameMatched = false;
            foreach (var token in tokens)
            {
                int s = ScoreOne(name, path, token);
                if (s == 0) { all = false; break; }
                if (s > 10) nameMatched = true;   // a match in the name, not only in the folder path
                score += s;
                why ??= Describe(name, token, s);
            }
            if (!all) continue;
            // Several words and none of them in the name: the folder happened to match, which is noise.
            if (tokens.Length > 1 && !nameMatched) continue;

            hits.Add(new SearchHit(_paths[i], _bytes[i], new DateTimeOffset(_modified[i], TimeSpan.Zero), score, why ?? ""));
        }

        hits.Sort((a, b) =>
        {
            int byScore = b.Score.CompareTo(a.Score);
            if (byScore != 0) return byScore;
            int bySize = b.Bytes.CompareTo(a.Bytes);
            return bySize != 0 ? bySize : string.CompareOrdinal(a.Path, b.Path);
        });

        return hits.Count <= limit ? hits : hits.GetRange(0, limit);
    }

    private static int ScoreOne(string name, string path, string token)
    {
        if (name.Equals(token, StringComparison.Ordinal)) return 100;
        if (name.StartsWith(token, StringComparison.Ordinal)) return 70;
        if (name.Contains(" " + token, StringComparison.Ordinal) || name.Contains("_" + token, StringComparison.Ordinal)
            || name.Contains("-" + token, StringComparison.Ordinal) || name.Contains("." + token, StringComparison.Ordinal)) return 55;
        if (name.Contains(token, StringComparison.Ordinal)) return 35;
        if (path.Contains(token, StringComparison.Ordinal)) return 10;
        return 0;
    }

    private static string Describe(string name, string token, int score) => score switch
    {
        100 => "the name is exactly this",
        70 => "the name starts with it",
        55 => "a word in the name starts with it",
        35 => "the name contains it",
        _ => "the folder path contains it",
    };

    // ---- persistence: one length-prefixed file, no rescan on start ----

    public void Save(string path)
    {
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
        using var w = new BinaryWriter(fs, Encoding.UTF8, leaveOpen: false);
        w.Write(2);                 // format version
        w.Write(Root);
        w.Write(Count);
        w.Write(TotalBytes);
        for (int i = 0; i < Count; i++)
        {
            w.Write(_paths[i]);
            w.Write(_bytes[i]);
            w.Write(_modified[i]);
        }
    }

    public static FileIndex Load(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        using var r = new BinaryReader(fs, Encoding.UTF8, leaveOpen: false);
        var version = r.ReadInt32();
        if (version != 2) throw new InvalidDataException("unsupported index format: " + version);
        var index = new FileIndex { Root = r.ReadString() };
        int n = r.ReadInt32();
        index.TotalBytes = r.ReadInt64();
        index._paths = new string[n];
        index._names = new string[n];
        index._folders = new string[n];
        index._lowerNames = new string[n];
        index._lowerPaths = new string[n];
        index._bytes = new long[n];
        index._modified = new long[n];
        for (int i = 0; i < n; i++)
        {
            var p = r.ReadString();
            index._paths[i] = p;
            var name = Path.GetFileName(p);
            index._names[i] = name;
            index._folders[i] = Path.GetDirectoryName(p) ?? "";
            index._lowerNames[i] = name.ToLowerInvariant();
            index._lowerPaths[i] = p.ToLowerInvariant();
            index._bytes[i] = r.ReadInt64();
            index._modified[i] = r.ReadInt64();
        }
        return index;
    }
}
