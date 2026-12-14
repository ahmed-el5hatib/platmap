using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class TreeStoreTests : IDisposable
{
    private readonly string _root;

    public TreeStoreTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-tree-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "photos", "2020"));
        File.WriteAllBytes(Path.Combine(_root, "photos", "2020", "a.jpg"), new byte[3000]);
        File.WriteAllBytes(Path.Combine(_root, "notes.txt"), new byte[120]);
        TreeStore.Forget(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
        TreeStore.Forget(_root);
    }

    private ScanResult Scan() => Walker.Scan(_root, new ScanOptions { CollectFiles = true });

    [Fact]
    public void ASavedTreeComesBackWithTheSameShapeAndSizes()
    {
        var scan = Scan();
        var bytes = TreeStore.Save(scan);
        Assert.True(bytes > 0);

        var loaded = TreeStore.TryLoad(_root);
        Assert.NotNull(loaded);
        Assert.Equal(scan.Root.Bytes, loaded!.Root.Bytes);
        Assert.Equal(scan.FileCount, loaded.FileCount);
        Assert.Equal(scan.Root.Children.Count, loaded.Root.Children.Count);
        Assert.NotNull(loaded.FromCacheAt);
        Assert.True((DateTimeOffset.UtcNow - loaded.FromCacheAt!.Value).TotalMinutes < 5);
    }

    [Fact]
    public void EveryPathIsRebuiltCorrectly()
    {
        TreeStore.Save(Scan());
        var loaded = TreeStore.TryLoad(_root)!;
        var photos = loaded.Root.Children.Single(c => c.Name == "photos");
        Assert.Equal(Path.Combine(_root, "photos"), photos.Path);
        var year = photos.Children.Single(c => c.Name == "2020");
        Assert.Equal(Path.Combine(_root, "photos", "2020"), year.Path);
        Assert.Equal(Path.Combine(_root, "photos", "2020", "a.jpg"), year.Children.Single(c => c.Name == "a.jpg").Path);
    }

    [Fact]
    public void ModifiedTimesAndItemCountsSurvive()
    {
        var scan = Scan();
        TreeStore.Save(scan);
        var loaded = TreeStore.TryLoad(_root)!;
        var notes = loaded.Root.Children.Single(c => c.Name == "notes.txt");
        Assert.True(notes.IsFile);
        Assert.Equal(120, notes.Bytes);
        Assert.NotNull(notes.Modified);
        Assert.Equal(scan.Root.Children.Single(c => c.Name == "notes.txt").Modified, notes.Modified);
    }

    [Fact]
    public void ARefusedFolderStaysMarkedAsRefused()
    {
        if (OperatingSystem.IsWindows()) return;   // needs unix permissions
        var secret = Path.Combine(_root, "secret");
        Directory.CreateDirectory(secret);
        File.SetUnixFileMode(secret, UnixFileMode.None);
        try
        {
            var scan = Scan();
            TreeStore.Save(scan);
            var loaded = TreeStore.TryLoad(_root)!;
            Assert.Contains(loaded.Denied, d => d.EndsWith("secret"));
            Assert.True(loaded.Root.Children.Single(c => c.Name == "secret").Denied);
        }
        finally
        {
            File.SetUnixFileMode(secret, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void NoFileMeansNoTreeAndADamagedOneIsIgnored()
    {
        Assert.Null(TreeStore.TryLoad(_root));
        Directory.CreateDirectory(TreeStore.Folder);
        File.WriteAllText(TreeStore.PathFor(_root), "junk");
        Assert.Null(TreeStore.TryLoad(_root));
    }

    [Fact]
    public void ATreeForAnotherFolderIsNotUsed()
    {
        TreeStore.Save(Scan());
        Assert.Null(TreeStore.TryLoad(Path.Combine(_root, "photos")));
    }
}
