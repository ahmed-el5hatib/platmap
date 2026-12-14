using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class FolderListingTests : IDisposable
{
    private readonly string _root;

    public FolderListingTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-listing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(_root, "*", SearchOption.AllDirectories))
                try { File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); } catch { }
            Directory.Delete(_root, true);
        }
        catch { }
    }

    private void Make(string name, int size)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
    }

    [Fact]
    public void EveryFileIsListedEvenWhenTheScanKeptOnlyTheBiggest()
    {
        for (int i = 0; i < 20; i++) Make($"file{i:00}.bin", 100 + i);

        var scan = Walker.Scan(_root, new ScanOptions { Threads = 1, TopFilesPerFolder = 2 });
        Assert.Equal(2, scan.Root.Children.Count(c => c.IsFile));

        var listing = FolderListing.Read(_root);

        Assert.True(listing.Ok);
        Assert.Equal(20, listing.Entries.Count);
        Assert.All(listing.Entries, e => Assert.True(e.IsFile));
    }

    [Fact]
    public void TheAppsOwnBinIsNotOneOfTheRows()
    {
        Make("keep.txt", 10);
        Make(".platmap-bin/2026-12-14/old.txt", 20);

        var listing = FolderListing.Read(_root);

        Assert.True(listing.Ok);
        Assert.Equal("keep.txt", listing.Entries.Single().Name);

        // Reading the bin itself still lists what is in it, so nothing is really hidden.
        var inside = FolderListing.Read(Path.Combine(_root, ".platmap-bin"));
        Assert.True(inside.Ok);
        Assert.Equal("2026-12-14", inside.Entries.Single().Name);
    }

    [Fact]
    public void AFilesSizeAndTimeComeFromTheDisk()
    {
        Make("note.txt", 4321);
        var when = new DateTime(2026, 5, 4, 3, 2, 1, DateTimeKind.Local);
        File.SetLastWriteTime(_root + "/note.txt", when);

        var listing = FolderListing.Read(_root);
        var entry = listing.Entries.Single();

        Assert.Equal(4321, entry.Bytes);
        Assert.True(entry.BytesKnown);
        Assert.Equal(when, entry.Modified!.Value.LocalDateTime);
    }

    [Fact]
    public void AFolderInTheScanCarriesItsScannedSize()
    {
        Make("sub/inner.bin", 900);

        var scan = Walker.Scan(_root, new ScanOptions { Threads = 1 });
        var known = scan.Root.Children.ToDictionary(c => c.Path, c => c);

        var listing = FolderListing.Read(_root, known);
        var sub = listing.Entries.Single(e => !e.IsFile);

        Assert.Equal(900, sub.Bytes);
        Assert.True(sub.BytesKnown);
        Assert.Equal(1, sub.ItemCount);
    }

    [Fact]
    public void AFolderTheScanNeverSawSaysItsSizeIsUnknownButCountsWhatIsInIt()
    {
        Make("fresh/one.txt", 10);
        Make("fresh/two.txt", 20);

        // An empty scan: nothing is known about any folder here.
        var listing = FolderListing.Read(_root, new Dictionary<string, Node>());
        var fresh = listing.Entries.Single(e => !e.IsFile);

        Assert.False(fresh.BytesKnown);
        Assert.Equal(2, fresh.ItemCount);
    }

    [Fact]
    public void ADotFileIsListedToo()
    {
        Make(".hidden.txt", 7);
        Make("shown.txt", 8);

        var listing = FolderListing.Read(_root);

        Assert.Equal(2, listing.Entries.Count);
        Assert.Contains(listing.Entries, e => e.Name == ".hidden.txt");
    }

    [Fact]
    public void AFolderThatCannotBeReadIsASentenceAndNotACrash()
    {
        var locked = Path.Combine(_root, "locked");
        Directory.CreateDirectory(locked);
        File.SetUnixFileMode(locked, UnixFileMode.None);

        var listing = FolderListing.Read(locked);

        Assert.False(listing.Ok);
        Assert.Contains("does not allow", listing.Problem);
        Assert.Empty(listing.Entries);
    }

    [Fact]
    public void AFolderThatIsGoneSaysSo()
    {
        var listing = FolderListing.Read(Path.Combine(_root, "not-there"));

        Assert.False(listing.Ok);
        Assert.Contains("gone", listing.Problem);
    }
}
