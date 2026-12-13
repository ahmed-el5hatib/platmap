using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class UndoTests : IDisposable
{
    private readonly string _root;
    private readonly Journal _journal;

    public UndoTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-undo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _journal = new Journal(Path.Combine(_root, "journal.jsonl"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private string Make(string name, int size = 10)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
        return path;
    }

    [Fact]
    public void ARenameIsPutBack()
    {
        var original = Make("note.txt", 42);
        var edits = new Edits(_journal);
        Assert.True(edits.Rename(original, "renamed.txt").Ok);

        var undo = Undo.LastMove(_journal);

        Assert.True(undo.Ok);
        Assert.True(File.Exists(original));
        Assert.False(File.Exists(Path.Combine(_root, "renamed.txt")));
        Assert.Equal(42, new FileInfo(original).Length);
    }

    [Fact]
    public void AMoveIntoAnotherFolderIsPutBack()
    {
        var file = Make("a.bin", 7);
        Directory.CreateDirectory(Path.Combine(_root, "dest"));
        Assert.True(new Edits(_journal).MoveTo(file, Path.Combine(_root, "dest")).Ok);

        var undo = Undo.LastMove(_journal);

        Assert.True(undo.Ok);
        Assert.True(File.Exists(file));
        Assert.False(File.Exists(Path.Combine(_root, "dest", "a.bin")));
    }

    [Fact]
    public void TheUndoIsWrittenDownLikeAnyOtherMove()
    {
        var file = Make("a.bin");
        Directory.CreateDirectory(Path.Combine(_root, "dest"));
        new Edits(_journal).MoveTo(file, Path.Combine(_root, "dest"));

        Undo.LastMove(_journal);

        var undone = _journal.Records.Last();
        Assert.Equal(JournalOp.Move, undone.Op);
        Assert.Equal("done", undone.State);
        Assert.Equal("undo", undone.Reason);
    }

    [Fact]
    public void WithNothingWrittenDownItSaysSo()
    {
        var undo = Undo.LastMove(_journal);

        Assert.False(undo.Ok);
        Assert.Contains("nothing to undo", undo.Sentence);
    }

    [Fact]
    public void AFileThatHasMovedOnIsNotChased()
    {
        var file = Make("a.bin");
        Directory.CreateDirectory(Path.Combine(_root, "dest"));
        new Edits(_journal).MoveTo(file, Path.Combine(_root, "dest"));
        File.Delete(Path.Combine(_root, "dest", "a.bin"));

        var undo = Undo.LastMove(_journal);

        Assert.False(undo.Ok);
        Assert.Contains("not where the last change left it", undo.Sentence);
    }

    [Fact]
    public void SomethingAlreadyInTheWayStopsIt()
    {
        var file = Make("a.bin");
        Directory.CreateDirectory(Path.Combine(_root, "dest"));
        new Edits(_journal).MoveTo(file, Path.Combine(_root, "dest"));
        Make("a.bin", 99);

        var undo = Undo.LastMove(_journal);

        Assert.False(undo.Ok);
        Assert.Contains("already something at", undo.Sentence);
        Assert.Equal(99, new FileInfo(file).Length);
    }

    [Fact]
    public void AFolderMoveIsPutBackWithEverythingInsideIt()
    {
        var dir = Path.Combine(_root, "project");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "inside.txt"), new byte[5]);
        Directory.CreateDirectory(Path.Combine(_root, "dest"));
        new Edits(_journal).MoveTo(dir, Path.Combine(_root, "dest"));

        var undo = Undo.LastMove(_journal);

        Assert.True(undo.Ok);
        Assert.True(File.Exists(Path.Combine(dir, "inside.txt")));
    }
}
