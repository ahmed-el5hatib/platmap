using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class BinTests : IDisposable
{
    private readonly string _root;

    public BinTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-bin-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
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
    public void MovingAFilePutsItInTheBinAndRestoringBringsItBack()
    {
        var path = Make("docs/report.txt", "the original words");
        var bin = new Bin(_root);

        var entry = bin.Move(path, "test");

        Assert.False(File.Exists(path));
        Assert.True(File.Exists(entry.BinPath));
        Assert.Equal("the original words", File.ReadAllText(entry.BinPath));
        Assert.Equal(path, entry.OriginalPath);

        var records = bin.Journal.Records.Where(r => r.Id == entry.Id).ToList();
        Assert.Equal(2, records.Count);
        Assert.Equal("intent", records[0].State);
        Assert.Equal("done", records[1].State);

        bin.Restore(entry.Id);
        Assert.True(File.Exists(path));
        Assert.Equal("the original words", File.ReadAllText(path));
        Assert.Empty(bin.Entries());
    }

    [Fact]
    public void RestoreNeverOverwritesSomethingThatAppearedSince()
    {
        var path = Make("docs/report.txt", "the original words");
        var bin = new Bin(_root);
        var entry = bin.Move(path);
        File.WriteAllText(path, "something new and important");

        Assert.Throws<InvalidOperationException>(() => bin.Restore(entry.Id));
        Assert.Equal("something new and important", File.ReadAllText(path));
    }

    [Fact]
    public void FoldersMoveAndRestoreWhole()
    {
        Make("project/node_modules/a/index.js", "a");
        Make("project/node_modules/b/index.js", "bb");
        Make("project/src/main.js", "main");
        var bin = new Bin(_root);

        var entry = bin.Move(Path.Combine(_root, "project/node_modules"));

        Assert.True(entry.IsDirectory);
        Assert.False(Directory.Exists(Path.Combine(_root, "project/node_modules")));
        Assert.True(Directory.Exists(Path.Combine(_root, "project/src")));

        bin.Restore(entry.Id);
        Assert.True(File.Exists(Path.Combine(_root, "project/node_modules/a/index.js")));
        Assert.True(File.Exists(Path.Combine(_root, "project/node_modules/b/index.js")));
    }

    [Fact]
    public void NothingOutsideTheAllowedRootsCanBeMoved()
    {
        var outside = Path.Combine(Path.GetTempPath(), "platmap-outside-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        var victim = Path.Combine(outside, "keep.txt");
        File.WriteAllText(victim, "not yours");
        try
        {
            var bin = new Bin(_root);
            Assert.Throws<InvalidOperationException>(() => bin.Move(victim));
            Assert.True(File.Exists(victim));
        }
        finally { Directory.Delete(outside, true); }
    }

    [Fact]
    public void TheBinRefusesToMoveItself()
    {
        var bin = new Bin(_root);
        var inside = Make(".platmap-bin/loose.txt");
        Assert.Throws<InvalidOperationException>(() => bin.Move(inside));
    }

    [Fact]
    public void AMissingFileIsAnErrorNotASilentSuccess()
    {
        var bin = new Bin(_root);
        Assert.Throws<FileNotFoundException>(() => bin.Move(Path.Combine(_root, "nope.txt")));
    }

    [Fact]
    public void KillingTheRunBeforeTheMoveLeavesTheFileWhereItWas()
    {
        var path = Make("docs/report.txt");
        var bin = new Bin(_root);
        var destination = Path.Combine(bin.BinPath, "simulated", "report.txt");

        // A run that wrote its intent and then died before touching the file.
        bin.Journal.Begin("sim-1", JournalOp.Move, path, destination, 5, "simulated crash");

        var findings = bin.Recover();

        var finding = Assert.Single(findings);
        Assert.Equal("not-started", finding.Outcome);
        Assert.True(File.Exists(path));
        Assert.False(File.Exists(destination));
        Assert.Empty(bin.Journal.OpenIntents());
    }

    [Fact]
    public void KillingTheRunAfterTheMoveIsRecognisedAsDone()
    {
        var path = Make("docs/report.txt", "moved content");
        var bin = new Bin(_root);
        var entryDir = Path.Combine(bin.BinPath, "sim-2");
        Directory.CreateDirectory(entryDir);
        var destination = Path.Combine(entryDir, "report.txt");

        // Intent written, file moved, then the process died before recording the outcome.
        bin.Journal.Begin("sim-2", JournalOp.Move, path, destination, 13, "simulated crash");
        File.Move(path, destination);

        var findings = bin.Recover();

        var finding = Assert.Single(findings);
        Assert.Equal("done", finding.Outcome);
        Assert.Equal("moved content", File.ReadAllText(destination));
        var last = bin.Journal.Records.Last(r => r.Id == "sim-2");
        Assert.Equal("done", last.State);
    }

    [Fact]
    public void AJournalSurvivesARestartAndStillKnowsWhatWasOpen()
    {
        var path = Make("docs/report.txt");
        var bin = new Bin(_root);
        bin.Journal.Begin("sim-3", JournalOp.Move, path, Path.Combine(bin.BinPath, "x"), 5, "crash");

        var reopened = new Bin(_root);

        Assert.Single(reopened.Journal.OpenIntents());
        Assert.Single(reopened.Recover());
    }

    [Fact]
    public void EmptyingTheBinDeletesOnlyWhatIsInTheBin()
    {
        var keep = Make("docs/keep.txt", "keep me");
        var gone = Make("docs/gone.txt", "gone");
        var bin = new Bin(_root);
        bin.Move(gone);

        var purged = bin.Empty();

        Assert.Equal(1, purged);
        Assert.True(File.Exists(keep));
        Assert.False(File.Exists(gone));
        Assert.Empty(bin.Entries());
        Assert.Contains(bin.Journal.Records, r => r.Op == JournalOp.Purge && r.State == "done");
    }

    [Fact]
    public void EveryMoveLeavesAnEntryThatSurvivesARestart()
    {
        var path = Make("docs/report.txt", "content");
        var bin = new Bin(_root);
        var entry = bin.Move(path, "because");

        var reopened = new Bin(_root);
        var read = Assert.Single(reopened.Entries());

        Assert.Equal(entry.Id, read.Id);
        Assert.Equal(entry.OriginalPath, read.OriginalPath);
        Assert.Equal("because", read.Reason);
        reopened.Restore(read.Id);
        Assert.True(File.Exists(path));
    }
}
