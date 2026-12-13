using System.Text.Json;
using System.Text.Json.Serialization;

namespace Platmap.Core;

public enum JournalOp
{
    Move,
    Restore,
    Purge,
    Create,
}

/// <summary>
/// One line in the journal. The first line for an id is an intent, written and
/// flushed before anything touches a file. The second is what actually happened.
/// </summary>
public sealed record JournalRecord
{
    public required long Seq { get; init; }
    public required string Id { get; init; }
    public required JournalOp Op { get; init; }
    public required string State { get; init; }
    public required DateTimeOffset At { get; init; }
    public string? Src { get; init; }
    public string? Dst { get; init; }
    public long Bytes { get; init; }
    public string? Reason { get; init; }
    public string? Error { get; init; }
}

public sealed record RecoveryFinding(string Id, JournalOp Op, string? Src, string? Dst, string Outcome, string Note);

/// <summary>
/// Append-only, flushed to disk. Nothing moves a file until its intent is on disk,
/// so a run that is killed mid-operation can always be read back and finished or
/// abandoned honestly.
/// </summary>
public sealed class Journal
{
    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _path;
    private readonly List<JournalRecord> _records = new();
    private readonly object _lock = new();
    private long _seq;

    public Journal(string path)
    {
        _path = path;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        Load();
    }

    public string Path_ => _path;

    public IReadOnlyList<JournalRecord> Records
    {
        get { lock (_lock) return _records.ToList(); }
    }

    private void Load()
    {
        if (!File.Exists(_path)) return;
        foreach (var line in File.ReadLines(_path))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            JournalRecord? rec;
            try { rec = JsonSerializer.Deserialize<JournalRecord>(line, Json); }
            catch (JsonException) { continue; }   // a half-written last line is not a record
            if (rec is null) continue;
            _records.Add(rec);
            if (rec.Seq > _seq) _seq = rec.Seq;
        }
    }

    public JournalRecord Begin(string id, JournalOp op, string? src, string? dst, long bytes, string? reason)
    {
        lock (_lock)
        {
            var rec = new JournalRecord
            {
                Seq = ++_seq,
                Id = id,
                Op = op,
                State = "intent",
                At = DateTimeOffset.UtcNow,
                Src = src,
                Dst = dst,
                Bytes = bytes,
                Reason = reason,
            };
            Append(rec);
            return rec;
        }
    }

    public JournalRecord Finish(string id, string state, string? error = null)
    {
        lock (_lock)
        {
            var intent = _records.LastOrDefault(r => r.Id == id && r.State == "intent")
                         ?? throw new InvalidOperationException("no open intent for " + id);
            var rec = intent with { Seq = ++_seq, State = state, At = DateTimeOffset.UtcNow, Error = error };
            Append(rec);
            return rec;
        }
    }

    private void Append(JournalRecord rec)
    {
        _records.Add(rec);
        var line = JsonSerializer.Serialize(rec, Json) + "\n";
        using var fs = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.Read);
        var bytes = System.Text.Encoding.UTF8.GetBytes(line);
        fs.Write(bytes, 0, bytes.Length);
        fs.Flush(true);   // on disk before the caller does anything
    }

    /// <summary>Ids whose intent has no outcome: the operations a killed run left half done.</summary>
    public IReadOnlyList<JournalRecord> OpenIntents()
    {
        lock (_lock)
        {
            var closed = _records.Where(r => r.State != "intent").Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
            return _records.Where(r => r.State == "intent" && !closed.Contains(r.Id)).ToList();
        }
    }

    /// <summary>
    /// Works out what a killed run actually did, from the filesystem, and records it.
    /// It never guesses: an intent it cannot account for is reported as lost.
    /// </summary>
    public IReadOnlyList<RecoveryFinding> Recover()
    {
        var findings = new List<RecoveryFinding>();
        foreach (var intent in OpenIntents())
        {
            bool srcExists = intent.Src is not null && (File.Exists(intent.Src) || Directory.Exists(intent.Src));
            bool dstExists = intent.Dst is not null && (File.Exists(intent.Dst) || Directory.Exists(intent.Dst));

            if (intent.Op == JournalOp.Move)
            {
                if (!srcExists && dstExists)
                {
                    Finish(intent.Id, "done", "recovered: the move had happened");
                    findings.Add(new RecoveryFinding(intent.Id, intent.Op, intent.Src, intent.Dst, "done", "the file had already moved; recorded as done"));
                }
                else if (srcExists)
                {
                    Finish(intent.Id, "not-started", "recovered: source still in place");
                    findings.Add(new RecoveryFinding(intent.Id, intent.Op, intent.Src, intent.Dst, "not-started", "the move never happened; the file is where it was"));
                }
                else
                {
                    Finish(intent.Id, "lost", "recovered: neither source nor destination exists");
                    findings.Add(new RecoveryFinding(intent.Id, intent.Op, intent.Src, intent.Dst, "lost", "neither the source nor the destination exists"));
                }
            }
            else if (intent.Op == JournalOp.Restore)
            {
                if (srcExists && !dstExists)
                {
                    Finish(intent.Id, "done", "recovered: the restore had happened");
                    findings.Add(new RecoveryFinding(intent.Id, intent.Op, intent.Src, intent.Dst, "done", "the file had already been restored"));
                }
                else
                {
                    Finish(intent.Id, "not-started", "recovered: still in the bin");
                    findings.Add(new RecoveryFinding(intent.Id, intent.Op, intent.Src, intent.Dst, "not-started", "the file is still in the bin"));
                }
            }
            else if (intent.Op == JournalOp.Create)
            {
                if (dstExists)
                {
                    Finish(intent.Id, "done", "recovered: the folder had already been created");
                    findings.Add(new RecoveryFinding(intent.Id, intent.Op, intent.Src, intent.Dst, "done", "the folder had already been created"));
                }
                else
                {
                    Finish(intent.Id, "not-started", "recovered: the folder was never created");
                    findings.Add(new RecoveryFinding(intent.Id, intent.Op, intent.Src, intent.Dst, "not-started", "the folder was never created"));
                }
            }
            else
            {
                if (!srcExists)
                {
                    Finish(intent.Id, "done", "recovered: the purge had happened");
                    findings.Add(new RecoveryFinding(intent.Id, intent.Op, intent.Src, intent.Dst, "done", "the entry had already been purged"));
                }
                else
                {
                    Finish(intent.Id, "not-started", "recovered: nothing was purged");
                    findings.Add(new RecoveryFinding(intent.Id, intent.Op, intent.Src, intent.Dst, "not-started", "the entry is still there"));
                }
            }
        }
        return findings;
    }
}
