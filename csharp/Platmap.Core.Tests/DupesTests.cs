using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class DupesTests : IDisposable
{
    private readonly string _root;

    public DupesTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-dupes-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private void Write(string relative, byte[] bytes)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    [Fact]
    public void IdenticalFilesAreOneGroupAndDifferentContentIsNot()
    {
        var same = Enumerable.Repeat((byte)7, 20_000).ToArray();
        var other = Enumerable.Repeat((byte)9, 20_000).ToArray();
        Write("a/one.bin", same);
        Write("b/two.bin", same);
        Write("b/three.bin", same);
        Write("c/different.bin", other);

        var result = DuplicateFinder.Find(_root);
        var group = Assert.Single(result.Groups);
        Assert.Equal(3, group.Paths.Count);
        Assert.True(group.Exact);
        Assert.Equal(40_000, result.Wasted);
        Assert.DoesNotContain(group.Paths, p => p.EndsWith("different.bin"));
    }

    [Fact]
    public void FilesThatDifferAfterTheFirstBlockAreNotDuplicates()
    {
        var head = Enumerable.Repeat((byte)1, 100_000).ToArray();
        var a = head.Concat(Enumerable.Repeat((byte)2, 100_000)).ToArray();
        var b = head.Concat(Enumerable.Repeat((byte)3, 100_000)).ToArray();
        Write("a.bin", a);
        Write("b.bin", b);

        var result = DuplicateFinder.Find(_root);
        Assert.Empty(result.Groups);
        Assert.Equal(0, result.Wasted);
    }

    [Fact]
    public void BigFilesAreReportedAsHeadOnlyAndNotCountedAsFreeSpace()
    {
        var bytes = Enumerable.Repeat((byte)5, 8000).ToArray();
        Write("a.bin", bytes);
        Write("b.bin", bytes);

        var result = DuplicateFinder.Find(_root, new DupesOptions { MaxFullHashBytes = 1024 });
        var group = Assert.Single(result.Groups);
        Assert.False(group.Exact);
        Assert.Equal(0, result.Wasted);
        Assert.Equal(8000, group.Wasted);
    }

    [Fact]
    public void TinyFilesAreIgnoredByDefault()
    {
        Write("a.txt", new byte[] { 1, 2, 3 });
        Write("b.txt", new byte[] { 1, 2, 3 });
        Assert.Empty(DuplicateFinder.Find(_root).Groups);
        Assert.Single(DuplicateFinder.Find(_root, new DupesOptions { MinBytes = 1 }).Groups);
    }

    [Fact]
    public void EmptyFilesAreNotDuplicatesWorthReporting()
    {
        Write("a.empty", Array.Empty<byte>());
        Write("b.empty", Array.Empty<byte>());
        Assert.Empty(DuplicateFinder.Find(_root, new DupesOptions { MinBytes = 0 }).Groups);
    }

    [Fact]
    public void WastedSpaceIsCountedOncePerExtraCopy()
    {
        var bytes = Enumerable.Repeat((byte)4, 5000).ToArray();
        Write("a.bin", bytes);
        Write("b.bin", bytes);
        Write("c.bin", bytes);
        var result = DuplicateFinder.Find(_root);
        Assert.Equal(10_000, result.Wasted);
        Assert.Equal(10_000, result.Groups.Single().Wasted);
    }
}
