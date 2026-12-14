using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class WalkerTests : IDisposable
{
    private readonly string _root;

    public WalkerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private void Make(string relative, int size)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllBytes(path, new byte[size]);
    }

    [Fact]
    public void TotalsMatchWhatWasWritten()
    {
        Make("a.bin", 1000);
        Make("sub/b.bin", 2000);
        Make("sub/deep/c.bin", 3000);

        var result = Walker.Scan(_root, new ScanOptions { Threads = 4 });

        Assert.Equal(6000, result.Root.Bytes);
        Assert.Equal(3, result.FileCount);
        Assert.Empty(result.Denied);

        var sub = result.Root.Children.Single(c => c.Name == "sub");
        Assert.Equal(5000, sub.Bytes);
        Assert.Equal(2, sub.ItemCount);
    }

    [Fact]
    public void SymlinksAreNotFollowedOrCounted()
    {
        Make("real/x.bin", 500);
        try { System.IO.File.CreateSymbolicLink(Path.Combine(_root, "link"), Path.Combine(_root, "real")); }
        catch (IOException) { return; }  // filesystem without symlink support

        var result = Walker.Scan(_root, new ScanOptions { Threads = 2 });
        Assert.Equal(500, result.Root.Bytes);
        Assert.Equal(1, result.FileCount);
    }

    [Fact]
    public void UnreadableFolderIsNamedNotZeroed()
    {
        Make("open/x.bin", 700);
        Make("locked/y.bin", 900);
        var locked = Path.Combine(_root, "locked");
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            var result = Walker.Scan(_root, new ScanOptions { Threads = 2 });
            if (result.Denied.Count == 0) return;   // running as root: nothing is unreadable
            Assert.Contains(result.Denied, p => p.Contains("locked"));
            var node = result.Root.Children.Single(c => c.Name == "locked");
            Assert.True(node.Denied);
        }
        finally { File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
    }

    [Fact]
    public void ChildrenAreSortedLargestFirst()
    {
        Make("small/a.bin", 10);
        Make("big/b.bin", 5000);
        Make("mid/c.bin", 100);

        var result = Walker.Scan(_root, new ScanOptions { Threads = 3 });
        var names = result.Root.Children.Select(c => c.Name).ToList();
        Assert.Equal(new[] { "big", "mid", "small" }, names);
    }

    [Fact]
    public void ScanningTwiceGivesTheSameTree()
    {
        Make("a/one.bin", 10);
        Make("b/two.bin", 20);
        Make("b/three.bin", 30);

        var first = Walker.Scan(_root, new ScanOptions { Threads = 8 });
        var second = Walker.Scan(_root, new ScanOptions { Threads = 1 });
        Assert.Equal(first.Root.Bytes, second.Root.Bytes);
        Assert.Equal(first.FileCount, second.FileCount);
        Assert.Equal(first.Root.Children.Select(c => c.Name), second.Root.Children.Select(c => c.Name));
    }

    [Fact]
    public void MissingRootIsAnErrorNotAnEmptyTree()
    {
        Assert.Throws<DirectoryNotFoundException>(() => Walker.Scan(Path.Combine(_root, "nope")));
    }

    [Fact]
    public void TheAppsOwnBinIsNeverWalked()
    {
        Make("keep.bin", 1000);
        Make("sub/keep2.bin", 2000);
        Make("sub/.platmap-bin/old.bin", 4000);
        Make(".platmap-bin/old2.bin", 8000);

        var scan = Walker.Scan(_root, new ScanOptions { Threads = 1, CollectFiles = true });

        Assert.Equal(2, scan.FileCount);
        Assert.Equal(3000, scan.Root.Bytes);
        Assert.All(scan.Files, f => Assert.DoesNotContain(".platmap-bin", f.Path, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void AnEmptyFolderIsStillInTheList()
    {
        Directory.CreateDirectory(Path.Combine(_root, "empty"));
        Make("file.bin", 100);

        var result = Walker.Scan(_root, new ScanOptions { Threads = 2 });

        var empty = result.Root.Children.FirstOrDefault(c => c.Name == "empty");
        Assert.NotNull(empty);
        Assert.Equal(0, empty!.Bytes);
        Assert.Equal(0, empty.ItemCount);
        Assert.False(empty.IsFile);
    }

    [Fact]
    public void AFolderHoldingOnlyAnEmptyFolderIsInTheListToo()
    {
        Directory.CreateDirectory(Path.Combine(_root, "outer", "inner"));

        var result = Walker.Scan(_root, new ScanOptions { Threads = 2 });

        var outer = result.Root.Children.FirstOrDefault(c => c.Name == "outer");
        Assert.NotNull(outer);
        Assert.Equal(0, outer!.Bytes);
        Assert.Equal(1, outer.ItemCount);
        Assert.Contains(outer.Children, c => c.Name == "inner");
    }

    [Fact]
    public void TheWalkSaysHowFarItHasGotAndEndsWithTheRealNumbers()
    {
        var root = Path.Combine(Path.GetTempPath(), "platmap-progress-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(root, "a"));
        File.WriteAllText(Path.Combine(root, "one.txt"), "1");
        File.WriteAllText(Path.Combine(root, "a", "two.txt"), "22");

        var seen = new List<ScanProgress>();
        var scan = Walker.Scan(root, new ScanOptions { OnProgress = p => { lock (seen) seen.Add(p); } });

        Assert.NotEmpty(seen);
        var last = seen[^1];
        Assert.Equal(scan.FileCount, last.Files);
        Assert.Equal(scan.Folders, last.Folders);
        Assert.Equal(root, last.Folder);
        Assert.False(scan.Stopped);
    }

    [Fact]
    public void StoppingTheWalkKeepsWhatItHadReadAndSaysItStopped()
    {
        var root = Path.Combine(Path.GetTempPath(), "platmap-stop-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        for (int i = 0; i < 5; i++) File.WriteAllText(Path.Combine(root, "f" + i + ".txt"), "x");

        var cancel = new CancellationTokenSource();
        cancel.Cancel();
        var scan = Walker.Scan(root, new ScanOptions { Cancel = cancel.Token });

        Assert.True(scan.Stopped);
        Assert.True(scan.FileCount <= 5);
    }
}
