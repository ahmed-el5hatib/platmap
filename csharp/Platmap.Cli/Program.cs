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
            var plan = CleanupPlan.FromDuplicates(dupes);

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
