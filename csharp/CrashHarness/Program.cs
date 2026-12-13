using Platmap.Core;
using System.Security.Cryptography;
using System.Text;

// Usage:
//   CrashHarness move   <root> <count>   create files, then move them into the bin one by one
//   CrashHarness verify <root> <count>   recover, check nothing was lost, restore everything
// The point is to be killed with SIGKILL in the middle of the moves.

string mode = args.Length > 0 ? args[0] : "move";
string root = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "platmap-crash");
int count = args.Length > 2 ? int.Parse(args[2]) : 200;

string Content(int i) => "file number " + i + " " + new string((char)('a' + i % 26), 40);
string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..16];
string dataDir = Path.Combine(root, "data");
string Name(int i) => $"f{i:D4}.txt";

if (mode == "prepare")
{
    Directory.CreateDirectory(dataDir);
    for (int i = 0; i < count; i++) File.WriteAllText(Path.Combine(dataDir, Name(i)), Content(i));
    Console.WriteLine("prepared " + count);
    return 0;
}

if (mode == "move")
{
    var bin = new Bin(root);
    for (int i = 0; i < count; i++)
    {
        bin.Move(Path.Combine(dataDir, Name(i)), "crash test");
        Console.WriteLine("moved " + i);
    }
    Console.WriteLine("all moved");
    return 0;
}

if (mode == "verify")
{
    var bin = new Bin(root);
    var findings = bin.Recover();
    var entries = bin.Entries();

    // 1. nothing lost: every file is either in place or in the bin, with the right content
    var inBin = entries.Select(e => Path.GetFileName(e.OriginalPath)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    int inPlace = 0, inBinCount = 0, bad = 0;
    for (int i = 0; i < count; i++)
    {
        var original = Path.Combine(dataDir, Name(i));
        if (File.Exists(original))
        {
            if (Hash(File.ReadAllText(original)) != Hash(Content(i))) bad++;
            inPlace++;
        }
        else if (inBin.Contains(Name(i)))
        {
            var entry = entries.First(e => Path.GetFileName(e.OriginalPath) == Name(i));
            if (!File.Exists(entry.BinPath) || Hash(File.ReadAllText(entry.BinPath)) != Hash(Content(i))) bad++;
            inBinCount++;
        }
        else bad++;
    }

    // 2. recovery left nothing open
    int open = bin.Journal.OpenIntents().Count;

    // 3. everything in the bin can be put back exactly
    int restored = 0;
    foreach (var entry in bin.Entries().ToList())
    {
        bin.Restore(entry.Id);
        restored++;
    }
    int back = 0;
    for (int i = 0; i < count; i++)
    {
        var original = Path.Combine(dataDir, Name(i));
        if (File.Exists(original) && Hash(File.ReadAllText(original)) == Hash(Content(i))) back++;
    }

    Console.WriteLine($"verify: inPlace={inPlace} inBin={inBinCount} bad={bad} openIntents={open} restored={restored} backAfterRestore={back} findings={findings.Count}");
    foreach (var f in findings.Take(6)) Console.WriteLine($"  finding {f.Id}: {f.Outcome} - {f.Note}");
    return (bad == 0 && open == 0 && back == count) ? 0 : 1;
}

Console.Error.WriteLine("unknown mode");
return 2;
