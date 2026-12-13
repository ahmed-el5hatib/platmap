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

    /// <summary>When this index was built. Shown to the user, so they know how fresh it is.</summary>
    public DateTimeOffset BuiltAt { get; private set; } = DateTimeOffset.UtcNow;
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
        index.BuiltAt = DateTimeOffset.UtcNow;
        index.EnsureTokenIndex();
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

    // ---- token dictionary: how search stays fast as the drive fills ----
    // Every file contributes the words in its path. A query word is matched
    // against the *dictionary* of words (a few hundred thousand of them) rather
    // than against every file, then only the files holding a matching word are
    // scored. Substring matching inside the dictionary is what keeps "photo"
    // finding "myphoto.jpg": nothing has to start with the query.
    private string[] _tokenList = Array.Empty<string>();
    private int[][] _tokenFiles = Array.Empty<int[]>();
    private bool _tokenIndexReady;

    private void EnsureTokenIndex()
    {
        if (!_tokenIndexReady) BuildTokenIndex();
    }

    private void BuildTokenIndex()
    {
        var map = new Dictionary<string, List<int>>(Count, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < Count; i++)
        {
            seen.Clear();
            foreach (var tok in Words(_lowerPaths[i]))
            {
                if (!seen.Add(tok)) continue;
                if (!map.TryGetValue(tok, out var list)) map[tok] = list = new List<int>(2);
                list.Add(i);
            }
        }
        var keys = new string[map.Count];
        map.Keys.CopyTo(keys, 0);
        Array.Sort(keys, StringComparer.Ordinal);
        var postings = new int[keys.Length][];
        for (int i = 0; i < keys.Length; i++) postings[i] = map[keys[i]].ToArray();
        _tokenList = keys;
        _tokenFiles = postings;
        _tokenIndexReady = true;
    }

    /// <summary>The alphanumeric words in a string, lowercased already by the caller.</summary>
    private static IEnumerable<string> Words(string s)
    {
        int start = -1;
        for (int i = 0; i <= s.Length; i++)
        {
            bool alnum = i < s.Length && char.IsLetterOrDigit(s[i]);
            if (alnum) { if (start < 0) start = i; }
            else if (start >= 0)
            {
                if (i - start >= 2) yield return s.Substring(start, i - start);
                start = -1;
            }
        }
    }

    public IReadOnlyList<SearchHit> Search(string query, int limit = 50) => Search(query, limit, useIndex: true);

    /// <summary>useIndex:false forces the plain full scan. Used to check the index against it.</summary>
    public IReadOnlyList<SearchHit> Search(string query, int limit, bool useIndex)
    {
        var tokens = (query ?? "").ToLowerInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0) return Array.Empty<SearchHit>();

        var candidates = useIndex ? Candidates(tokens) : null;
        if (candidates is null) return Scan(tokens, limit, null);

        var hits = new List<SearchHit>(Math.Min(limit * 8, 512));
        foreach (var i in candidates)
        {
            var hit = Evaluate(i, tokens);
            if (hit is not null) hits.Add(hit);
        }
        return Rank(hits, limit);
    }

    /// <summary>
    /// Files that could possibly match, or null when the query has to be scanned:
    /// a word shorter than two characters, one carrying a separator ("usr/lib"),
    /// or one so common that its candidate list is most of the drive - scoring
    /// 90% of the files is a scan with extra steps.
    /// </summary>
    private int[]? Candidates(string[] tokens)
    {
        EnsureTokenIndex();
        var common = Math.Max(256, Count / 10);
        HashSet<int>? best = null;
        foreach (var token in tokens)
        {
            var words = Words(token).ToArray();
            if (words.Length == 0) return null;
            foreach (var w in words) if (w.Length < 2) return null;

            HashSet<int>? forToken = null;
            foreach (var w in words)
            {
                var part = new HashSet<int>();
                foreach (var i in Lookup(w))
                {
                    part.Add(i);
                    if (part.Count > common) return null;
                }
                if (forToken is null) forToken = part;
                else forToken.IntersectWith(part);
            }
            if (forToken is null || forToken.Count == 0) return Array.Empty<int>();
            if (best is null) best = forToken;
            else { best.IntersectWith(forToken); if (best.Count == 0) return Array.Empty<int>(); }
        }
        if (best is null) return Array.Empty<int>();
        var result = new int[best.Count];
        best.CopyTo(result);
        Array.Sort(result);
        return result;
    }

    /// <summary>File numbers holding a word that contains the query word.</summary>
    private IEnumerable<int> Lookup(string word)
    {
        for (int i = 0; i < _tokenList.Length; i++)
            if (_tokenList[i].Contains(word, StringComparison.Ordinal))
                foreach (var f in _tokenFiles[i]) yield return f;
    }

    private IReadOnlyList<SearchHit> Scan(string[] tokens, int limit, int[]? _)
    {
        var chunks = new List<SearchHit>[Environment.ProcessorCount];
        Parallel.For(0, Environment.ProcessorCount, w =>
        {
            var local = new List<SearchHit>(64);
            int from = (int)((long)Count * w / Environment.ProcessorCount);
            int to = (int)((long)Count * (w + 1) / Environment.ProcessorCount);
            for (int i = from; i < to; i++)
            {
                var hit = Evaluate(i, tokens);
                if (hit is not null) local.Add(hit);
            }
            chunks[w] = local;
        });
        var hits = new List<SearchHit>(Math.Min(limit * 8, 512));
        foreach (var chunk in chunks) if (chunk is not null) hits.AddRange(chunk);
        return Rank(hits, limit);
    }

    private static IReadOnlyList<SearchHit> Rank(List<SearchHit> hits, int limit)
    {
        hits.Sort((a, b) =>
        {
            int byScore = b.Score.CompareTo(a.Score);
            if (byScore != 0) return byScore;
            int bySize = b.Bytes.CompareTo(a.Bytes);
            return bySize != 0 ? bySize : string.CompareOrdinal(a.Path, b.Path);
        });
        return hits.Count <= limit ? hits : hits.GetRange(0, limit);
    }

    private SearchHit? Evaluate(int i, string[] tokens)
    {
        var name = _lowerNames[i];
        var path = _lowerPaths[i];
        int score = 0;
        string? why = null;
        bool nameMatched = false;
        foreach (var token in tokens)
        {
            int s = ScoreOne(name, path, token);
            if (s == 0) return null;
            if (s > 10) nameMatched = true;
            score += s;
            why ??= Describe(name, token, s);
        }
        if (tokens.Length > 1 && !nameMatched) return null;
        return new SearchHit(_paths[i], _bytes[i], new DateTimeOffset(_modified[i], TimeSpan.Zero), score, why ?? "");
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
        w.Write(4);                 // format version
        w.Write(BuiltAt.UtcTicks);
        EnsureTokenIndex();
        w.Write(_tokenList.Length);
        for (int t = 0; t < _tokenList.Length; t++)
        {
            w.Write(_tokenList[t]);
            var files = _tokenFiles[t];
            w.Write(files.Length);
            foreach (var f in files) w.Write(f);
        }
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
        if (version is not (2 or 3 or 4)) throw new InvalidDataException("unsupported index format: " + version);
        DateTimeOffset builtAt = DateTimeOffset.UtcNow;
        if (version == 4) builtAt = new DateTimeOffset(r.ReadInt64(), TimeSpan.Zero);
        string[]? tokens = null;
        int[][]? tokenFiles = null;
        if (version >= 3)
        {
            int tokenCount = r.ReadInt32();
            tokens = new string[tokenCount];
            tokenFiles = new int[tokenCount][];
            for (int t = 0; t < tokenCount; t++)
            {
                tokens[t] = r.ReadString();
                int m = r.ReadInt32();
                var files = new int[m];
                for (int k = 0; k < m; k++) files[k] = r.ReadInt32();
                tokenFiles[t] = files;
            }
        }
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
        index.BuiltAt = builtAt;
        if (version >= 3 && tokens is not null && tokenFiles is not null)
        {
            index._tokenList = tokens;
            index._tokenFiles = tokenFiles;
            index._tokenIndexReady = true;   // no rebuild on start: it came off the file
        }
        else index.EnsureTokenIndex();
        return index;
    }
}

/// <summary>
/// Where an index lives between runs, so opening the app does not mean reading the
/// whole drive again. One file per folder that was indexed, in the app's own folder.
/// </summary>
public static class IndexStore
{
    public static string Folder => Path.Combine(Settings.Folder, "index");

    public static string PathFor(string root)
    {
        var normal = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (normal.Length == 0) normal = root;
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(normal.ToLowerInvariant()));
        return Path.Combine(Folder, Convert.ToHexString(bytes)[..16].ToLowerInvariant() + ".idx");
    }

    /// <summary>Loads a saved index, or returns null. A missing or damaged file is not an error.</summary>
    public static FileIndex? TryLoad(string root)
    {
        var path = PathFor(root);
        try
        {
            if (!File.Exists(path)) return null;
            var index = FileIndex.Load(path);
            if (!string.Equals(index.Root.TrimEnd(Path.DirectorySeparatorChar), root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                return null;
            return index;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Writes to a temporary file and moves it into place: a crash mid-save leaves the old index intact.</summary>
    public static long Save(FileIndex index)
    {
        var path = PathFor(index.Root);
        Directory.CreateDirectory(Folder);
        var temp = path + ".tmp";
        index.Save(temp);
        File.Move(temp, path, overwrite: true);
        return new FileInfo(path).Length;
    }

    public static void Forget(string root)
    {
        try { File.Delete(PathFor(root)); } catch { }
    }
}
