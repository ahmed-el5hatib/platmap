using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class BulkActionsTests : IDisposable
{
    private readonly string _root;

    public BulkActionsTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-bulk-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private string Make(string name, int size)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, new byte[size]);
        return path;
    }

    [Fact]
    public void ThreeFilesMoveAndTheirBytesAreCounted()
    {
        var a = Make("a.txt", 1000);
        var b = Make("b.txt", 2000);
        var c = Make("c.txt", 3000);

        var result = BulkActions.MoveToBin(new Bin(_root), new[] { a, b, c }, "test");

        Assert.True(result.AllMoved);
        Assert.Equal(3, result.Moved);
        Assert.Equal(3, result.Total);
        Assert.Equal(6000, result.Bytes);
        Assert.False(File.Exists(a));
        Assert.False(File.Exists(b));
        Assert.False(File.Exists(c));
        Assert.Contains("Moved 3 items", result.Summary);
    }

    [Fact]
    public void EveryFileInTheBatchIsInTheJournalAndCanComeBack()
    {
        var a = Make("a.txt", 10);
        var b = Make("b.txt", 20);
        var bin = new Bin(_root);

        BulkActions.MoveToBin(bin, new[] { a, b }, "test");

        var done = bin.Journal.Records.Where(r => r.Op == JournalOp.Move && r.State == "done").ToList();
        Assert.Equal(2, done.Count);
        var restored = bin.Restore(done[0].Id);
        Assert.True(File.Exists(restored.OriginalPath));
    }

    [Fact]
    public void AFileThatIsAlreadyGoneIsASentenceAndTheRestStillMove()
    {
        var a = Make("a.txt", 10);
        var b = Make("b.txt", 20);
        var gone = Path.Combine(_root, "not-there.txt");

        var result = BulkActions.MoveToBin(new Bin(_root), new[] { a, gone, b }, "test");

        Assert.False(result.AllMoved);
        Assert.Equal(2, result.Moved);
        Assert.Equal(3, result.Total);
        Assert.Single(result.Failed);
        Assert.Contains("gone", result.Failed[0].Sentence, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Moved 2 of 3", result.Summary);
        Assert.Contains("not-there.txt", result.Summary);
        Assert.False(File.Exists(a));
        Assert.False(File.Exists(b));
    }

    [Fact]
    public void WhenNothingMovesTheSummarySaysSo()
    {
        var result = BulkActions.MoveToBin(new Bin(_root), new[] { Path.Combine(_root, "one.txt"), Path.Combine(_root, "two.txt") }, "test");

        Assert.Equal(0, result.Moved);
        Assert.Equal(2, result.Total);
        Assert.StartsWith("Nothing moved.", result.Summary);
    }

    [Fact]
    public void AnEmptyBatchChangesNothingAndSaysNothingMoved()
    {
        var result = BulkActions.MoveToBin(new Bin(_root), Array.Empty<string>(), "test");

        Assert.Equal(0, result.Total);
        Assert.Equal("Nothing was picked, so nothing moved.", result.Summary);
    }

    [Fact]
    public void OneItemReadsAsOneItemNotAsOneItems()
    {
        var a = Make("only.txt", 512);

        var result = BulkActions.MoveToBin(new Bin(_root), new[] { a }, "test");

        Assert.Contains("Moved 1 item (", result.Summary);
        Assert.DoesNotContain("1 items", result.Summary);
    }

    [Fact]
    public void AFolderInTheBatchMovesWithEverythingInsideIt()
    {
        var dir = Path.Combine(_root, "folder");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "inside.txt"), new byte[42]);
        var file = Make("loose.txt", 8);

        var result = BulkActions.MoveToBin(new Bin(_root), new[] { dir, file }, "test");

        Assert.True(result.AllMoved);
        Assert.False(Directory.Exists(dir));
        Assert.Equal(50, result.Bytes);
    }
}
