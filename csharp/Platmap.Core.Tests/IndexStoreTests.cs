using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class IndexStoreTests : IDisposable
{
    private readonly string _root;

    public IndexStoreTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-store-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        File.WriteAllBytes(Path.Combine(_root, "photo.jpg"), new byte[100]);
        Directory.CreateDirectory(Path.Combine(_root, "holiday"));
        File.WriteAllBytes(Path.Combine(_root, "holiday", "myphoto.jpg"), new byte[200]);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
        IndexStore.Forget(_root);
    }

    private FileIndex Build() => FileIndex.Build(Walker.Scan(_root, new ScanOptions { CollectFiles = true }));

    [Fact]
    public void AnIndexSurvivesOnDiskAndAnswersTheSameAfterALoad()
    {
        var built = Build();
        var bytes = IndexStore.Save(built);
        Assert.True(bytes > 0);

        var loaded = IndexStore.TryLoad(_root);
        Assert.NotNull(loaded);
        Assert.Equal(built.Count, loaded!.Count);
        Assert.Equal(
            built.Search("photo", 50).Select(h => h.Path),
            loaded.Search("photo", 50).Select(h => h.Path));
        Assert.Equal(built.BuiltAt, loaded.BuiltAt);
        Assert.True((DateTimeOffset.UtcNow - loaded.BuiltAt).TotalMinutes < 5, "the built time came back with the file");
    }

    [Fact]
    public void NoFileMeansNoIndexRatherThanAnError()
    {
        IndexStore.Forget(_root);
        Assert.Null(IndexStore.TryLoad(_root));
    }

    [Fact]
    public void ADamagedFileIsIgnoredRatherThanCrashingTheStart()
    {
        Directory.CreateDirectory(IndexStore.Folder);
        File.WriteAllText(IndexStore.PathFor(_root), "not an index");
        Assert.Null(IndexStore.TryLoad(_root));
    }

    [Fact]
    public void AnIndexForAnotherFolderIsNotUsed()
    {
        var built = Build();
        IndexStore.Save(built);
        var other = Path.Combine(_root, "holiday");
        Assert.Null(IndexStore.TryLoad(other));
    }

    [Fact]
    public void SavingLeavesNoTemporaryFileBehind()
    {
        IndexStore.Save(Build());
        Assert.False(File.Exists(IndexStore.PathFor(_root) + ".tmp"));
    }

    [Fact]
    public void EachFolderGetsItsOwnPath()
    {
        Assert.NotEqual(IndexStore.PathFor(_root), IndexStore.PathFor(Path.Combine(_root, "holiday")));
        Assert.Equal(IndexStore.PathFor(_root), IndexStore.PathFor(_root + Path.DirectorySeparatorChar));
    }
}
