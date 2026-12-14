using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class TransfersTests : IDisposable
{
    private readonly string _root;
    private readonly Edits _edits;

    public TransfersTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-transfer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "from"));
        Directory.CreateDirectory(Path.Combine(_root, "to"));
        _edits = new Edits(new Journal(Path.Combine(_root, "journal.jsonl")));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private string From(string name, int size)
    {
        var path = Path.Combine(_root, "from", name);
        File.WriteAllBytes(path, new byte[size]);
        return path;
    }

    private string To => Path.Combine(_root, "to");

    [Fact]
    public void ACopiedFileIsInBothPlacesByteForByte()
    {
        var source = From("note.txt", 1234);

        var result = _edits.CopyTo(source, To);

        Assert.True(result.Ok);
        Assert.True(File.Exists(source));
        Assert.Equal(1234, new FileInfo(Path.Combine(To, "note.txt")).Length);
        Assert.Contains("Copied note.txt into to.", result.Sentence);
    }

    [Fact]
    public void AMovedFileLeavesTheOldFolderAndIsWrittenDownFirst()
    {
        var source = From("note.txt", 99);

        var result = _edits.MoveTo(source, To);

        Assert.True(result.Ok);
        Assert.False(File.Exists(source));
        Assert.True(File.Exists(Path.Combine(To, "note.txt")));
        var records = new Journal(Path.Combine(_root, "journal.jsonl")).Records;
        Assert.Contains(records, r => r.Op == JournalOp.Move && r.State == "done" && r.Src == source);
    }

    [Fact]
    public void ANameThatIsAlreadyThereStopsItAndNothingIsOverwritten()
    {
        var source = From("note.txt", 10);
        File.WriteAllBytes(Path.Combine(To, "note.txt"), new byte[5]);

        var result = _edits.CopyTo(source, To);

        Assert.False(result.Ok);
        Assert.Contains("already has something called note.txt", result.Sentence);
        Assert.Equal(5, new FileInfo(Path.Combine(To, "note.txt")).Length);
        Assert.True(File.Exists(source));
    }

    [Fact]
    public void PuttingItWhereItAlreadyIsSaysSo()
    {
        var source = From("note.txt", 10);

        var result = _edits.MoveTo(source, Path.Combine(_root, "from"));

        Assert.False(result.Ok);
        Assert.Contains("already in", result.Sentence);
        Assert.True(File.Exists(source));
    }

    [Fact]
    public void AFolderCannotBePutInsideItself()
    {
        var inner = Path.Combine(_root, "from", "deep");
        Directory.CreateDirectory(inner);

        var result = _edits.CopyTo(Path.Combine(_root, "from"), inner);

        Assert.False(result.Ok);
        Assert.Contains("inside itself", result.Sentence);
    }

    [Fact]
    public void AFolderCopiesWithEverythingInsideIt()
    {
        var folder = Path.Combine(_root, "from", "project");
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        File.WriteAllBytes(Path.Combine(folder, "a.txt"), new byte[10]);
        File.WriteAllBytes(Path.Combine(folder, "sub", "b.txt"), new byte[20]);

        var result = _edits.CopyTo(folder, To);

        Assert.True(result.Ok);
        Assert.True(File.Exists(Path.Combine(To, "project", "a.txt")));
        Assert.Equal(20, new FileInfo(Path.Combine(To, "project", "sub", "b.txt")).Length);
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public void AMissingFileIsASentenceAndTheRestOfTheBatchStillGoes()
    {
        var a = From("a.txt", 100);
        var b = From("b.txt", 200);
        var gone = Path.Combine(_root, "from", "gone.txt");

        var result = Transfers.To(_edits, new[] { a, gone, b }, To, copy: true);

        Assert.Equal(2, result.Done);
        Assert.Equal(3, result.Total);
        Assert.Equal(300, result.Bytes);
        Assert.Single(result.Failed);
        Assert.Contains("Copied 2 of 3 items", result.Summary);
        Assert.Contains("gone.txt", result.Summary);
        Assert.True(File.Exists(Path.Combine(To, "a.txt")));
    }

    [Fact]
    public void TheSummarySaysCopiedOrMovedAndHowMuch()
    {
        var a = From("a.txt", 1500);
        var b = From("b.txt", 2500);

        var copy = Transfers.To(_edits, new[] { a }, To, copy: true);
        var move = Transfers.To(_edits, new[] { b }, To, copy: false);

        Assert.StartsWith("Copied 1 item (", copy.Summary);
        Assert.Contains("into to.", copy.Summary);
        Assert.StartsWith("Moved 1 item (", move.Summary);
        Assert.DoesNotContain("1 items", move.Summary);
    }

    [Fact]
    public void AnEmptyBatchChangesNothing()
    {
        var result = Transfers.To(_edits, Array.Empty<string>(), To, copy: false);

        Assert.Equal(0, result.Total);
        Assert.Equal("Nothing was picked, so nothing was moved.", result.Summary);
    }

    [Fact]
    public void TheSameFileCannotBeCopiedTwiceIntoOneFolder()
    {
        var a = From("a.txt", 10);

        var first = _edits.CopyTo(a, To);
        var second = _edits.CopyTo(a, To);

        Assert.True(first.Ok);
        Assert.False(second.Ok);
        Assert.Contains("already has something called a.txt", second.Sentence);
    }
}
