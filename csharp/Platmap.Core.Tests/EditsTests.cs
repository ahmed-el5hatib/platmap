using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class EditsTests : IDisposable
{
    private readonly string _root;
    private readonly Journal _journal;
    private readonly Edits _edits;

    public EditsTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-edits-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _journal = new Journal(Path.Combine(_root, ".platmap-bin", "journal.jsonl"));
        _edits = new Edits(_journal);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private string Make(string relative, string content = "hello")
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void RenamingAFileKeepsItsContentAndSaysWhereItWent()
    {
        var path = Make("docs/report.txt", "the original words");

        var result = _edits.Rename(path, "final.txt");

        Assert.True(result.Ok);
        Assert.Equal("Renamed report.txt to final.txt.", result.Sentence);
        Assert.Equal(Path.Combine(_root, "docs", "final.txt"), result.NewPath);
        Assert.False(File.Exists(path));
        Assert.Equal("the original words", File.ReadAllText(result.NewPath!));
    }

    [Fact]
    public void ARenameIsInTheJournalAsAnIntentThenADone()
    {
        var path = Make("docs/report.txt");

        var result = _edits.Rename(path, "final.txt");

        var id = Path.GetFileName(Path.GetDirectoryName(result.NewPath!)) is null ? null : (string?)null;
        var records = _journal.Records.Where(r => r.Op == JournalOp.Move).ToList();
        Assert.Equal(2, records.Count);
        Assert.Equal("intent", records[0].State);
        Assert.Equal(path, records[0].Src);
        Assert.Equal(result.NewPath, records[0].Dst);
        Assert.Equal("done", records[1].State);
        Assert.Equal(records[0].Id, records[1].Id);
        Assert.Empty(_journal.OpenIntents());
        Assert.Null(id);
    }

    [Fact]
    public void RenamingAFolderWorks()
    {
        Directory.CreateDirectory(Path.Combine(_root, "old"));
        File.WriteAllText(Path.Combine(_root, "old", "inside.txt"), "kept");

        var result = _edits.Rename(Path.Combine(_root, "old"), "new");

        Assert.True(result.Ok);
        Assert.False(Directory.Exists(Path.Combine(_root, "old")));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(_root, "new", "inside.txt")));
    }

    [Fact]
    public void ANameThatIsAlreadyThereIsRefusedAndNothingMoves()
    {
        var path = Make("docs/report.txt", "one");
        var other = Make("docs/final.txt", "two");

        var result = _edits.Rename(path, "final.txt");

        Assert.False(result.Ok);
        Assert.Contains("already something called final.txt", result.Sentence);
        Assert.Equal("one", File.ReadAllText(path));
        Assert.Equal("two", File.ReadAllText(other));
        Assert.Empty(_journal.Records);
    }

    [Fact]
    public void TheSameNameIsNotARename()
    {
        var path = Make("docs/report.txt");

        var result = _edits.Rename(path, "report.txt");

        Assert.False(result.Ok);
        Assert.Equal("The name has not changed.", result.Sentence);
        Assert.Empty(_journal.Records);
    }

    [Theory]
    [InlineData("", "cannot be empty")]
    [InlineData("a/b", "cannot contain / or \\")]
    [InlineData("a:b", "cannot contain any of")]
    [InlineData("what?", "cannot contain any of")]
    [InlineData("trail.", "cannot end with a dot or a space")]
    [InlineData("space ", "cannot end with a dot or a space")]
    [InlineData("CON", "for a device")]
    [InlineData("lpt1.txt", "for a device")]
    public void ABadNameIsRefusedWithTheRuleItBroke(string name, string expected)
    {
        var path = Make("docs/report.txt", "untouched");

        var result = _edits.Rename(path, name);

        Assert.False(result.Ok);
        Assert.Contains(expected, result.Sentence);
        Assert.Contains("Nothing was renamed", result.Sentence);
        Assert.Equal("untouched", File.ReadAllText(path));
        Assert.Empty(_journal.Records);
    }

    [Fact]
    public void AGoneFileIsASentenceNotACrash()
    {
        var result = _edits.Rename(Path.Combine(_root, "nope.txt"), "other.txt");

        Assert.False(result.Ok);
        Assert.Contains("gone", result.Sentence);
    }

    [Fact]
    public void AFolderIsMadeAndJournalsACreate()
    {
        var result = _edits.NewFolder(_root, "New folder");

        Assert.True(result.Ok);
        Assert.Equal("Made the folder New folder.", result.Sentence);
        Assert.True(Directory.Exists(Path.Combine(_root, "New folder")));
        var records = _journal.Records.Where(r => r.Op == JournalOp.Create).ToList();
        Assert.Equal(2, records.Count);
        Assert.Equal("intent", records[0].State);
        Assert.Null(records[0].Src);
        Assert.Equal("done", records[1].State);
        Assert.Empty(_journal.OpenIntents());
    }

    [Fact]
    public void AFolderNameThatIsTakenIsRefused()
    {
        Directory.CreateDirectory(Path.Combine(_root, "notes"));

        var result = _edits.NewFolder(_root, "notes");

        Assert.False(result.Ok);
        Assert.Contains("already something called notes", result.Sentence);
        Assert.Empty(_journal.Records);
    }

    [Fact]
    public void ABadFolderNameIsRefused()
    {
        var result = _edits.NewFolder(_root, "a\\b");

        Assert.False(result.Ok);
        Assert.Contains("Nothing was created", result.Sentence);
        Assert.Empty(_journal.Records);
    }

    [Fact]
    public void AKilledRunThatNeverMadeTheFolderSaysSo()
    {
        var target = Path.Combine(_root, "half-made");
        _journal.Begin("sim-create-1", JournalOp.Create, null, target, 0, "new folder");

        var findings = _journal.Recover();

        var finding = Assert.Single(findings);
        Assert.Equal("not-started", finding.Outcome);
        Assert.False(Directory.Exists(target));
        Assert.Empty(_journal.OpenIntents());
    }

    [Fact]
    public void AKilledRunThatMadeTheFolderSaysItWasMade()
    {
        var target = Path.Combine(_root, "made");
        _journal.Begin("sim-create-2", JournalOp.Create, null, target, 0, "new folder");
        Directory.CreateDirectory(target);

        var findings = _journal.Recover();

        var finding = Assert.Single(findings);
        Assert.Equal("done", finding.Outcome);
        Assert.True(Directory.Exists(target));
        Assert.Empty(_journal.OpenIntents());
    }
}
