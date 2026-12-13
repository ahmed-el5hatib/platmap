using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class IndexTests : IDisposable
{
    private readonly string _root;

    public IndexTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-index-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private void Make(string relative, int size = 100)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
    }

    private FileIndex Build()
    {
        var scan = Walker.Scan(_root, new ScanOptions { CollectFiles = true });
        return FileIndex.Build(scan);
    }

    [Fact]
    public void IndexesEveryFileWithItsSize()
    {
        Make("a/one.txt", 10);
        Make("b/two.txt", 20);
        var index = Build();
        Assert.Equal(2, index.Count);
        Assert.Equal(30, index.TotalBytes);
    }

    [Fact]
    public void ExactNameBeatsPrefixBeatsSubstringBeatsFolder()
    {
        Make("deep/nested/photo.jpg");
        Make("photo.jpg");
        Make("photos-of-egypt.jpg");
        Make("holiday/myphoto.jpg");

        var index = Build();
        var hits = index.Search("photo").Select(h => Path.GetFileName(h.Path)).ToList();

        Assert.Equal("photo.jpg", hits[0]);
        Assert.Contains("photos-of-egypt.jpg", hits);
        Assert.Contains("myphoto.jpg", hits);
        Assert.True(hits.IndexOf("photos-of-egypt.jpg") < hits.IndexOf("myphoto.jpg"));
    }

    [Fact]
    public void EveryWordHasToAppear()
    {
        Make("docs/annual-report.pdf");
        Make("docs/annual-summary.pdf");
        var index = Build();
        var hits = index.Search("annual report").Select(h => Path.GetFileName(h.Path)).ToList();
        Assert.Single(hits);
        Assert.Equal("annual-report.pdf", hits[0]);
    }

    [Fact]
    public void CaseDoesNotMatter()
    {
        Make("Documents/Invoice-2026.PDF");
        var index = Build();
        Assert.Single(index.Search("invoice"));
        Assert.Single(index.Search("INVOICE"));
        Assert.Single(index.Search("2026"));
    }

    [Fact]
    public void FolderNamesAreSearchableToo()
    {
        Make("Projects/platmap/src/main.cs");
        var index = Build();
        var hit = Assert.Single(index.Search("platmap"));
        Assert.Contains("main.cs", hit.Path);
        Assert.Contains("folder path", hit.Why);
    }

    [Fact]
    public void EmptyQueryReturnsNothing()
    {
        Make("a.txt");
        var index = Build();
        Assert.Empty(index.Search(""));
        Assert.Empty(index.Search("   "));
    }

    [Fact]
    public void NoMatchIsAnEmptyAnswerNotAnError()
    {
        Make("a.txt");
        var index = Build();
        Assert.Empty(index.Search("nothinglikethis"));
    }

    [Fact]
    public void LargerFileWinsATie()
    {
        Make("a/big.txt", 5000);
        Make("b/small.txt", 10);
        var index = Build();
        var hits = index.Search("txt");
        Assert.Equal(2, hits.Count);
        Assert.True(hits[0].Bytes > hits[1].Bytes);
    }

    [Fact]
    public void SaveAndLoadGiveTheSameAnswersWithoutRescanning()
    {
        Make("x/alpha.txt");
        Make("y/beta.txt");
        var index = Build();
        var path = Path.Combine(_root, "index.bin");
        index.Save(path);

        var loaded = FileIndex.Load(path);
        Assert.Equal(index.Count, loaded.Count);
        Assert.Equal(index.TotalBytes, loaded.TotalBytes);
        Assert.Equal(
            index.Search("alpha").Select(h => h.Path),
            loaded.Search("alpha").Select(h => h.Path));
    }

    [Fact]
    public void LimitIsRespected()
    {
        for (int i = 0; i < 20; i++) Make($"many/file{i:D2}.txt");
        var index = Build();
        Assert.Equal(5, index.Search("file", 5).Count);
    }
}
