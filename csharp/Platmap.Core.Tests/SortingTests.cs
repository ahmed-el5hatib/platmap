using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class SortingTests
{
    private static Node Folder(string name, long bytes, int items = 0, DateTimeOffset? modified = null) =>
        new() { Name = name, Path = "/x/" + name, Bytes = bytes, ItemCount = items, Modified = modified };

    private static Node File(string name, long bytes, DateTimeOffset? modified = null) =>
        new() { Name = name, Path = "/x/" + name, Bytes = bytes, IsFile = true, Modified = modified };

    private static string[] Names(IEnumerable<Node> nodes) => nodes.Select(n => n.Name).ToArray();

    [Fact]
    public void NamesReadAToZAndBack()
    {
        var nodes = new[] { Folder("zeta", 10), Folder("Alpha", 20), Folder("beta", 30) };

        Assert.Equal(new[] { "Alpha", "beta", "zeta" }, Names(Sorting.Order(nodes, SortKey.Name, ascending: true)));
        Assert.Equal(new[] { "zeta", "beta", "Alpha" }, Names(Sorting.Order(nodes, SortKey.Name, ascending: false)));
    }

    [Fact]
    public void SizePutsTheLargestFirstByDefaultDirection()
    {
        var nodes = new[] { Folder("small", 10), Folder("big", 900), Folder("middle", 400) };

        Assert.False(Sorting.DefaultAscending(SortKey.Size));
        Assert.Equal(new[] { "big", "middle", "small" }, Names(Sorting.Order(nodes, SortKey.Size, ascending: false)));
        Assert.Equal(new[] { "small", "middle", "big" }, Names(Sorting.Order(nodes, SortKey.Size, ascending: true)));
    }

    [Fact]
    public void ItemCountOrdersByHowFullAFolderIs()
    {
        var nodes = new[] { Folder("a", 1, items: 3), Folder("b", 1, items: 90), Folder("c", 1, items: 12) };

        Assert.Equal(new[] { "b", "c", "a" }, Names(Sorting.Order(nodes, SortKey.Items, ascending: false)));
    }

    [Fact]
    public void ModifiedPutsTheNewestFirstAndFilesWithNoTimeLast()
    {
        var old = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var recent = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var nodes = new[] { Folder("old", 1, modified: old), Folder("none", 1), Folder("recent", 1, modified: recent) };

        Assert.Equal(new[] { "recent", "old", "none" }, Names(Sorting.Order(nodes, SortKey.Modified, ascending: false)));
        Assert.Equal(new[] { "none", "old", "recent" }, Names(Sorting.Order(nodes, SortKey.Modified, ascending: true)));
    }

    [Fact]
    public void EqualSizesAreBrokenByNameSoTwoRunsAgree()
    {
        var nodes = new[] { Folder("delta", 500), Folder("alpha", 500), Folder("charlie", 500) };

        Assert.Equal(new[] { "alpha", "charlie", "delta" }, Names(Sorting.Order(nodes, SortKey.Size, ascending: false)));
        // Same answer in the other direction, because the tie-break is not reversed.
        Assert.Equal(new[] { "alpha", "charlie", "delta" }, Names(Sorting.Order(nodes, SortKey.Size, ascending: true)));

        var shuffled = new[] { Folder("charlie", 500), Folder("delta", 500), Folder("alpha", 500) };
        Assert.Equal(
            Names(Sorting.Order(nodes, SortKey.Size, ascending: false)),
            Names(Sorting.Order(shuffled, SortKey.Size, ascending: false)));
    }

    [Fact]
    public void FoldersFirstPutsFoldersAboveFilesAndKeepsTheOrderInsideEachGroup()
    {
        var nodes = new[] { File("big.bin", 9000), Folder("docs", 10), File("small.txt", 5), Folder("pics", 4000) };

        var ordered = Sorting.Order(nodes, SortKey.Size, ascending: false, foldersFirst: true);

        Assert.Equal(new[] { "pics", "docs", "big.bin", "small.txt" }, Names(ordered));
    }

    [Fact]
    public void FoldersFirstOffMixesThemByTheKey()
    {
        var nodes = new[] { File("big.bin", 9000), Folder("docs", 10) };

        Assert.Equal(new[] { "big.bin", "docs" }, Names(Sorting.Order(nodes, SortKey.Size, ascending: false)));
    }

    [Fact]
    public void TheSameNamesWithDifferentCaseStillOrderTheSameWay()
    {
        var nodes = new[] { Folder("Report", 5), Folder("report", 5) };

        var ordered = Sorting.Order(nodes, SortKey.Name, ascending: true);

        Assert.Equal(2, ordered.Count);
        Assert.Equal(Names(ordered), Names(Sorting.Order(nodes.Reverse(), SortKey.Name, ascending: true)));
    }

    [Fact]
    public void FilteringKeepsTheNamesThatContainTheTextWhateverTheCase()
    {
        var nodes = new[] { Folder("Reports", 1), File("report.pdf", 2), Folder("Photos", 3) };

        Assert.Equal(new[] { "Reports", "report.pdf" }, Names(Filtering.ByName(nodes, "REPORT")));
    }

    [Fact]
    public void FilteringIgnoresSpacesAroundWhatWasTyped()
    {
        var nodes = new[] { File("notes.txt", 1) };

        Assert.Single(Filtering.ByName(nodes, "  notes  "));
    }

    [Fact]
    public void AnEmptyFilterKeepsEverythingAndAMissKeepsNothing()
    {
        var nodes = new[] { Folder("a", 1), Folder("b", 2) };

        Assert.Equal(2, Filtering.ByName(nodes, "").Count);
        Assert.Equal(2, Filtering.ByName(nodes, null).Count);
        Assert.Empty(Filtering.ByName(nodes, "nothing like this"));
    }

    [Fact]
    public void FilteringDoesNotChangeTheListItWasGiven()
    {
        var nodes = new List<Node> { Folder("a", 1), Folder("b", 2) };

        Filtering.ByName(nodes, "a");
        Sorting.Order(nodes, SortKey.Name, ascending: false);

        Assert.Equal(new[] { "a", "b" }, Names(nodes));
    }
}
