using Platmap.Core;
using System.Text.Json;
using System.Text.Json.Serialization;

// The safety-critical path as a command line, so the interface never reimplements it.
//   plan    <root> <out.json>     read-only: what could go, with its evidence
//   apply   <root> <plan.json>    move the planned files into the bin
//   bin     <root>                what is in the bin now
//   restore <root> <id>           put one file back where it came from
//   empty   <root>                permanently remove everything in the bin

var cmd = args.Length > 0 ? args[0] : "help";
var root = args.Length > 1 ? Path.GetFullPath(args[1]) : "/";
var json = new JsonSerializerOptions
{
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
};

try
{
    switch (cmd)
    {
        case "plan":
        {
            var outPath = args.Length > 2 ? args[2] : null;
            var scan = Walker.Scan(root, new ScanOptions { CollectFiles = true });
            var binPath = Path.Combine(root, ".platmap-bin");
            var dupes = DuplicateFinder.Find(root, new DupesOptions
            {
                Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { binPath },
            });
            var plan = CleanupPlan.FromDuplicates(dupes, protectedPaths: Settings.Load().Protected);

            var payload = new
            {
                root,
                scanned = new { files = scan.FileCount, folders = scan.Folders, bytes = scan.Root.Bytes, seconds = Math.Round(scan.Seconds, 2) },
                duplicateGroups = dupes.TotalGroups,
                wasted = dupes.Wasted,
                actionable = plan.Items.Count,
                bytes = plan.Bytes,
                items = plan.Items.Select(i => new { path = i.Path, bytes = i.Expected.Bytes, modified = i.Expected.Modified, hash = i.Expected.Hash, reason = i.Reason, id = i.SuggestionId }),
                skipped = plan.Skipped,
            };
            var text = JsonSerializer.Serialize(payload, json);
            if (outPath is not null) File.WriteAllText(outPath, text);
            Console.WriteLine(text);
            return 0;
        }

        case "apply":
        {
            var planPath = args.Length > 2 ? args[2] : throw new ArgumentException("apply needs a plan file");
            var plan = LoadPlan(planPath);
            var bin = new Bin(root);
            var outcomes = bin.Execute(plan);

            var payload = new
            {
                moved = outcomes.Where(o => o.Moved).Select(o => new { path = o.Path, entry = o.Entry!.Id, bytes = o.Entry.Bytes }),
                refused = outcomes.Where(o => !o.Moved).Select(o => new { path = o.Path, reason = o.Reason }),
                bytes = outcomes.Where(o => o.Moved).Sum(o => o.Entry!.Bytes),
                recovered = bin.Recover().Select(r => new { id = r.Id, outcome = r.Outcome, note = r.Note }),
            };
            Console.WriteLine(JsonSerializer.Serialize(payload, json));
            return 0;
        }

        case "index":
        {
            var outPath = args.Length > 2 ? args[2] : Path.Combine(Path.GetTempPath(), "platmap.idx");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var scan = Walker.Scan(root, new ScanOptions { CollectFiles = true });
            var built = FileIndex.Build(scan);
            built.Save(outPath);
            sw.Stop();
            var stats = built.Stats;
            var file = new FileInfo(outPath);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                root,
                files = stats.Files,
                bytes = stats.Bytes,
                scanSeconds = Math.Round(scan.Seconds, 2),
                indexSeconds = Math.Round(stats.BuildSeconds, 2),
                totalSeconds = Math.Round(sw.Elapsed.TotalSeconds, 2),
                filesPerSecond = Math.Round(stats.FilesPerSecond, 0),
                indexFile = outPath,
                indexBytes = file.Exists ? file.Length : 0,
            }, json));
            return 0;
        }

        case "search":
        {
            var idxPath = args.Length > 1 ? args[1] : throw new ArgumentException("search needs an index file");
            var query = args.Length > 2 ? args[2] : "";
            var limit = args.Length > 3 ? int.Parse(args[3]) : 20;
            var useIndex = !args.Contains("--scan");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var index = FileIndex.Load(idxPath);
            var loadMs = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            var hits = index.Search(query, limit, useIndex);
            sw.Stop();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                query,
                files = index.Count,
                loadMs = Math.Round(loadMs, 1),
                searchMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2),
                hits = hits.Count,
                results = hits.Select(h => new { path = h.Path, bytes = h.Bytes, score = h.Score, why = h.Why }),
            }, json));
            return 0;
        }

        case "settings":
        {
            var settings = Settings.Load();
            var action = args.Length > 1 ? args[1] : "show";
            if (action == "show")
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    path = Settings.DefaultPath,
                    startFolder = settings.StartFolder,
                    protectedPaths = settings.Protected,
                    excluded = settings.Excluded,
                    searchResults = settings.SearchResults,
                    logLevel = settings.LogLevel,
                    warning = settings.LoadWarning,
                }, json));
                return 0;
            }
            var key = args.Length > 2 ? args[2] : throw new ArgumentException("settings " + action + " needs a value");
            switch (action)
            {
                case "set": settings.StartFolder = Path.GetFullPath(key); break;
                case "protect": settings.Protected.Add(Path.GetFullPath(key)); break;
                case "unprotect": settings.Protected.RemoveAll(p => string.Equals(p, Path.GetFullPath(key), StringComparison.OrdinalIgnoreCase)); break;
                case "exclude": settings.Excluded.Add(Path.GetFullPath(key)); break;
                case "loglevel": settings.LogLevel = key; break;
                case "results": settings.SearchResults = int.Parse(key); break;
                default: throw new ArgumentException("unknown settings action: " + action);
            }
            settings.Normalised().Save();
            Console.WriteLine(JsonSerializer.Serialize(new { saved = Settings.DefaultPath, action, value = key }, json));
            return 0;
        }

        case "log":
        {
            var log = new LogFile(LogFile.DefaultPath, Settings.Load().LogLevel);
            var action = args.Length > 1 ? args[1] : "path";
            if (action == "test")
            {
                log.Info("log test line from Platmap.Cli");
                Console.WriteLine(JsonSerializer.Serialize(new { wrote = log.FilePath, files = log.Files() }, json));
                return 0;
            }
            Console.WriteLine(JsonSerializer.Serialize(new { path = log.FilePath, exists = File.Exists(log.FilePath), files = log.Files() }, json));
            return 0;
        }

        case "bin":
        {
            var bin = new Bin(root);
            var recovered = bin.Recover();
            var entries = bin.Entries();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                entries = entries.Select(e => new { id = e.Id, original = e.OriginalPath, bytes = e.Bytes, movedAt = e.MovedAt, reason = e.Reason, isDirectory = e.IsDirectory }),
                bytes = entries.Sum(e => e.Bytes),
                recovered = recovered.Select(r => new { id = r.Id, outcome = r.Outcome, note = r.Note }),
            }, json));
            return 0;
        }

        case "restore":
        {
            var id = args.Length > 2 ? args[2] : throw new ArgumentException("restore needs an entry id");
            var bin = new Bin(root);
            var entry = bin.Restore(id);
            Console.WriteLine(JsonSerializer.Serialize(new { restored = entry.OriginalPath, bytes = entry.Bytes }, json));
            return 0;
        }

        case "empty":
        {
            var bin = new Bin(root);
            var purged = bin.Empty();
            Console.WriteLine(JsonSerializer.Serialize(new { purged }, json));
            return 0;
        }

        default:
            Console.WriteLine("plan <root> [out.json] | apply <root> <plan.json> | bin <root> | restore <root> <id> | empty <root>");
            return 1;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    Console.WriteLine(JsonSerializer.Serialize(new { error = ex.Message }, json));
    return 2;
}

static CleanupPlan LoadPlan(string path)
{
    using var doc = JsonDocument.Parse(File.ReadAllText(path));
    var items = new List<CleanupItem>();
    foreach (var el in doc.RootElement.GetProperty("items").EnumerateArray())
    {
        var file = el.GetProperty("path").GetString()!;
        var bytes = el.GetProperty("bytes").GetInt64();
        var modified = el.GetProperty("modified").GetDateTimeOffset();
        var hash = el.GetProperty("hash").GetString() ?? "";
        items.Add(new CleanupItem(file, new FileExpectation(bytes, modified, hash), el.GetProperty("id").GetString() ?? "dupe", el.GetProperty("reason").GetString() ?? "duplicate"));
    }
    return new CleanupPlan { Items = items };
}
