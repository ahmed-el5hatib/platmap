using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

/// <summary>
/// The release gate: what the cleanup button is and is not allowed to touch.
/// </summary>
public class CleanupGateTests : IDisposable
{
    private readonly string _root;

    public CleanupGateTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-gate-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private string Make(string relative, byte[] content)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    private static byte[] Bytes(int size, byte value) => Enumerable.Repeat(value, size).ToArray();

    private void Age(string path, int days)
    {
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-days));
    }

    [Fact]
    public void PrefixOnlyGroupsAreDisplayOnlyAndNeverBecomeCleanupItems()
    {
        var content = Bytes(80_000, 9);
        Make("a.bin", content);
        Make("b.bin", content);

        // Force the finder to stop at a prefix match, as it does for very large files.
        var dupes = DuplicateFinder.Find(_root, new DupesOptions { MaxFullHashBytes = 1024 });
        Assert.Single(dupes.Groups);
        Assert.False(dupes.Groups[0].Exact);

        var plan = CleanupPlan.FromDuplicates(dupes);
        Assert.Empty(plan.Items);
        Assert.Contains(plan.Skipped, s => s.Contains("prefix"));
        Assert.True(File.Exists(Path.Combine(_root, "a.bin")));
        Assert.True(File.Exists(Path.Combine(_root, "b.bin")));
    }

    [Fact]
    public void OnlyFullyHashedGroupsBecomeItemsAndOneCopyIsAlwaysKept()
    {
        var content = Bytes(20_000, 4);
        Make("one.bin", content);
        Make("two.bin", content);
        Make("three.bin", content);

        var dupes = DuplicateFinder.Find(_root);
        var plan = CleanupPlan.FromDuplicates(dupes);

        Assert.Equal(2, plan.Items.Count);
        Assert.Equal(40_000, plan.Bytes);
    }

    [Fact]
    public void AFileThatChangedSinceTheScanIsRefusedAtMoveTime()
    {
        var content = Bytes(20_000, 6);
        var keepPath = Make("keep.bin", content);
        Age(keepPath, 30);
        var target = Make("copy.bin", content);

        var plan = CleanupPlan.FromDuplicates(DuplicateFinder.Find(_root));
        Assert.Single(plan.Items);

        // Someone edits the copy after the scan and before the confirm.
        File.WriteAllBytes(target, Bytes(20_000, 7));

        var bin = new Bin(_root);
        var outcomes = bin.Execute(plan);

        var outcome = Assert.Single(outcomes);
        Assert.False(outcome.Moved);
        Assert.True(outcome.Reason!.Contains("changed", StringComparison.OrdinalIgnoreCase)
                    || outcome.Reason.Contains("modified", StringComparison.OrdinalIgnoreCase), outcome.Reason);
        Assert.True(File.Exists(target));
        Assert.Empty(bin.Entries());
    }

    [Fact]
    public void AFileWhoseModifiedTimeChangedIsAlsoRefused()
    {
        var content = Bytes(20_000, 3);
        var keepPath = Make("keep.bin", content);
        Age(keepPath, 30);
        var target = Make("copy.bin", content);

        var plan = CleanupPlan.FromDuplicates(DuplicateFinder.Find(_root));
        File.SetLastWriteTimeUtc(target, DateTime.UtcNow.AddMinutes(-90));

        var bin = new Bin(_root);
        var outcome = Assert.Single(bin.Execute(plan));

        Assert.False(outcome.Moved);
        Assert.Contains("modified", outcome.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(target));
    }

    [Fact]
    public void AnUnchangedDuplicateIsMovedAndOneCopyRemains()
    {
        var content = Bytes(20_000, 2);
        var keep = Make("keep.bin", content);
        Age(keep, 30);
        var copy = Make("copy.bin", content);

        var plan = CleanupPlan.FromDuplicates(DuplicateFinder.Find(_root));
        var bin = new Bin(_root);
        var outcome = Assert.Single(bin.Execute(plan));

        Assert.True(outcome.Moved);
        Assert.True(File.Exists(keep));
        Assert.False(File.Exists(copy));
        Assert.Single(bin.Entries());
        Assert.Equal(2, bin.Journal.Records.Count(r => r.Id == outcome.Entry!.Id));
    }

    [Fact]
    public void LinkedPathsAreRefusedBeforeAnythingMoves()
    {
        var content = Bytes(20_000, 8);
        Make("real/keep.bin", content);
        var linkedDir = Path.Combine(_root, "linked");
        try { Directory.CreateSymbolicLink(linkedDir, Path.Combine(_root, "real")); }
        catch (IOException) { return; }   // no symlink support on this filesystem

        var bin = new Bin(_root);
        var ex = Assert.Throws<InvalidOperationException>(() => bin.Move(Path.Combine(linkedDir, "keep.bin")));
        Assert.Contains("link", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(Path.Combine(_root, "real", "keep.bin")));
    }

    [Fact]
    public void ALinkedFileInsideTheTreeIsNotOfferedOrMoved()
    {
        var content = Bytes(20_000, 5);
        Make("a.bin", content);
        Make("b.bin", content);
        var link = Path.Combine(_root, "c.bin");
        try { File.CreateSymbolicLink(link, Path.Combine(_root, "a.bin")); }
        catch (IOException) { return; }

        var plan = CleanupPlan.FromDuplicates(DuplicateFinder.Find(_root));
        var bin = new Bin(_root);

        foreach (var item in plan.Items)
        {
            if (item.Path == link)
                Assert.False(Assert.Single(bin.Execute(new CleanupPlan { Items = new[] { item } })).Moved);
        }
        Assert.True(File.Exists(Path.Combine(_root, "a.bin")));
    }

    [Fact]
    public void WindowsJunctionsAreRefusedTheSameWaySymlinksAre()
    {
        // Junctions only exist on Windows, so this one is proven when the suite runs there.
        if (!OperatingSystem.IsWindows()) return;

        var content = Bytes(20_000, 11);
        Make("real/keep.bin", content);
        var junction = Path.Combine(_root, "junction");
        var start = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{Path.Combine(_root, "real")}\"")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using var proc = System.Diagnostics.Process.Start(start);
        if (proc is null) return;
        proc.WaitForExit();
        if (proc.ExitCode != 0 || !Directory.Exists(junction)) return;

        var bin = new Bin(_root);
        var ex = Assert.Throws<InvalidOperationException>(() => bin.Move(Path.Combine(junction, "keep.bin")));
        Assert.Contains("junction", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(Path.Combine(_root, "real", "keep.bin")));
    }

    [Fact]
    public void RestoreRecreatesAFolderThatWasDeletedInTheMeantime()
    {
        var path = Make("deep/nested/report.txt", Bytes(10, 1));
        var bin = new Bin(_root);
        var entry = bin.Move(path);

        Directory.Delete(Path.Combine(_root, "deep"), true);
        bin.Restore(entry.Id);

        Assert.True(File.Exists(path));
    }

    [Fact]
    public void RestoreRefusesWhenADifferentFileNowHasTheSameName()
    {
        var path = Make("docs/report.txt", Bytes(10, 1));
        var bin = new Bin(_root);
        var entry = bin.Move(path);
        File.WriteAllBytes(path, Bytes(99, 2));

        var ex = Assert.Throws<InvalidOperationException>(() => bin.Restore(entry.Id));
        Assert.Contains("already exists", ex.Message);
        Assert.Equal(99, new FileInfo(path).Length);
    }
}

public class BinExclusionTests : IDisposable
{
    private readonly string _root;

    public BinExclusionTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-binex-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private string Make(string relative, byte[] content)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    [Fact]
    public void FilesInTheBinAreNeverProposedAgain()
    {
        var content = Enumerable.Repeat((byte)3, 20_000).ToArray();
        var keep = Make("keep.bin", content);
        File.SetLastWriteTimeUtc(keep, DateTime.UtcNow.AddDays(-30));
        Make("copy.bin", content);

        var bin = new Bin(_root);
        var first = CleanupPlan.FromDuplicates(DuplicateFinder.Find(_root));
        Assert.Single(first.Items);
        var moved = Assert.Single(bin.Execute(first));
        Assert.True(moved.Moved);

        // The bin now holds a copy of the kept file. It must not come back as a proposal.
        var second = CleanupPlan.FromDuplicates(DuplicateFinder.Find(_root));
        Assert.Empty(second.Items);
        Assert.Single(bin.Entries());
    }
}
