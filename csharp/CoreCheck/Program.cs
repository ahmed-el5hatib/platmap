using Platmap.Core;
using System.Diagnostics;

// A plain console check of the core against a real tree:
//   dotnet run -c Release -- /usr
var root = args.Length > 0 ? args[0] : "/usr";
var sw = Stopwatch.StartNew();

var scan = Walker.Scan(root, new ScanOptions { Threads = 8, CollectFiles = true });
Console.WriteLine($"walk   {root}: {scan.FileCount:N0} files, {Units.Human(scan.Root.Bytes)} ({Units.Exact(scan.Root.Bytes)}), {scan.Seconds:0.00}s, denied {scan.Denied.Count}");

var values = scan.Root.Children.Select(c => (double)c.Bytes).ToList();
var tiles = Treemap.Squarify(values, new Rect(0, 0, 1000, 600));
int overlaps = 0;
for (int i = 0; i < tiles.Length; i++)
    for (int j = i + 1; j < tiles.Length; j++)
        if (tiles[i].Rect.Overlaps(tiles[j].Rect)) overlaps++;
double worstError = 0, total = values.Sum();
for (int i = 0; i < tiles.Length; i++)
{
    double expected = values[i] / total * 600000;
    worstError = Math.Max(worstError, Math.Abs(tiles[i].Rect.Area - expected) / Math.Max(1, expected));
}
Console.WriteLine($"layout {tiles.Length} tiles, {overlaps} overlapping pairs, worst area error {worstError:E2}");

var dupes = DuplicateFinder.Find(root);
Console.WriteLine($"dupes  {dupes.TotalGroups} groups, {Units.Human(dupes.Wasted)} recoverable, {dupes.Hashed:N0} hashed, {dupes.Seconds:0.00}s");

var plan = CleanupPlan.FromDuplicates(dupes);
Console.WriteLine($"plan   {plan.Items.Count} actionable files, {Units.Human(plan.Bytes)}, {plan.Skipped.Count} groups display-only or skipped");

var ctx = new SuggestionContext
{
    TempRoots = new[] { "/tmp", "/var/tmp" },
    DownloadRoots = new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads") },
    Protected = new[] { "/var/lib/docker" },
    OldFileMinBytes = 50L << 20,
    OldFileAge = TimeSpan.FromDays(365),
};
var report = SuggestionEngine.Run(scan, dupes, ctx);
Console.WriteLine($"ideas  {report.Suggestions.Count} suggestions, {Units.Human(report.ReclaimableLow)} low risk, {Units.Human(report.ReclaimableMedium)} needs a look");
foreach (var g in report.Groups) Console.WriteLine($"       [{g.Risk,-10}] {Units.Human(g.Bytes),9}  {g.Title}");
Console.WriteLine($"total  {sw.Elapsed.TotalSeconds:0.00}s");
