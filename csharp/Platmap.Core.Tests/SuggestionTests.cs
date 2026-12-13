using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class SuggestionTests : IDisposable
{
    private readonly string _root;

    public SuggestionTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-sugg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private string Make(string relative, int size, DateTimeOffset? modified = null)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Enumerable.Repeat((byte)3, size).ToArray());
        if (modified is not null) File.SetLastWriteTimeUtc(path, modified.Value.UtcDateTime);
        return path;
    }

    private SuggestionContext Ctx(params string[] protectedPaths) => new()
    {
        Protected = protectedPaths,
        TempRoots = new[] { Path.Combine(_root, "temp") },
        DownloadRoots = new[] { Path.Combine(_root, "Downloads") },
        Now = new DateTimeOffset(2026, 12, 13, 0, 0, 0, TimeSpan.Zero),
    };

    [Fact]
    public void OldInstallersInDownloadsAreProposedAndFreshOnesAreNot()
    {
        Make("Downloads/old-setup.exe", 5000, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        Make("Downloads/new-setup.exe", 5000, new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero));

        var scan = Walker.Scan(_root, new ScanOptions { CollectFiles = true });
        var report = SuggestionEngine.Run(scan, null, Ctx());

        var installer = Assert.Single(report.Suggestions.Where(s => s.Rule == "installers"));
        Assert.Single(installer.Paths);
        Assert.Contains("old-setup.exe", installer.Paths[0]);
        Assert.Equal(5000, installer.Bytes);
        Assert.Equal(Risk.Low, installer.Risk);
        Assert.False(string.IsNullOrWhiteSpace(installer.IfWrong));
    }

    [Fact]
    public void ProtectedFoldersAreNeverProposed()
    {
        // Docker holds the test environments that must survive, whatever a rule thinks.
        var docker = Path.Combine(_root, "docker");
        Make("docker/overlay/node_modules/left-pad/index.js", 40_000);
        Make("docker/temp/junk.tmp", 90_000);
        Make("docker/a.bin", 12_000);
        Make("docker/b.bin", 12_000);

        var scan = Walker.Scan(_root, new ScanOptions { CollectFiles = true });
        var dupes = DuplicateFinder.Find(_root);
        var report = SuggestionEngine.Run(scan, dupes, Ctx(docker));

        Assert.DoesNotContain(report.Suggestions, s => s.Paths.Any(p => p.Contains("docker")));
        Assert.Equal(0, report.ReclaimableLow + report.ReclaimableMedium);
    }

    [Fact]
    public void DuplicateSuggestionsKeepOneCopyAndNeverProposeTheWholeGroup()
    {
        Make("one/x.bin", 9000);
        Make("two/x.bin", 9000);
        Make("three/x.bin", 9000);

        var scan = Walker.Scan(_root, new ScanOptions { CollectFiles = true });
        var dupes = DuplicateFinder.Find(_root);
        var report = SuggestionEngine.Run(scan, dupes, Ctx());

        var dupe = Assert.Single(report.Suggestions.Where(s => s.Rule == "duplicates"));
        Assert.Equal(2, dupe.Paths.Count);
        Assert.Equal(18_000, dupe.Bytes);
        Assert.DoesNotContain(dupe.Paths[0], dupe.Paths.Skip(1));
    }

    [Fact]
    public void TempFolderIsReportedAsOneProposalWithItsSize()
    {
        Make("temp/a.tmp", 3000);
        Make("temp/b.tmp", 4000);
        Make("keep/real.txt", 1000);

        var scan = Walker.Scan(_root, new ScanOptions { CollectFiles = true });
        var report = SuggestionEngine.Run(scan, null, Ctx());

        var temp = Assert.Single(report.Suggestions.Where(s => s.Rule == "temp"));
        Assert.Equal(7000, temp.Bytes);
        Assert.Equal(Risk.Low, temp.Risk);
        Assert.True(temp.Reversible);
    }

    [Fact]
    public void BuildArtifactsAreProposedOnlyWhereTheyLive()
    {
        Make("project/node_modules/lib/index.js", 20_000);
        Make("project/src/main.cs", 1000);
        Make("other/target/debug/bin.so", 8000);

        var scan = Walker.Scan(_root, new ScanOptions { CollectFiles = true });
        var report = SuggestionEngine.Run(scan, null, Ctx());

        var artifacts = report.Suggestions.Where(s => s.Rule == "build-artifacts").ToList();
        Assert.Equal(2, artifacts.Count);
        Assert.Contains(artifacts, a => a.Paths[0].EndsWith("node_modules"));
        Assert.Contains(artifacts, a => a.Paths[0].EndsWith("target"));
        Assert.DoesNotContain(artifacts, a => a.Paths[0].EndsWith("src"));
    }

    [Fact]
    public void OldLargeFilesNeedBothSizeAndAge()
    {
        var old = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var recent = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var big = 2_000_000;
        Make("media/old.iso", big, old);
        Make("media/new.iso", big, recent);
        Make("media/small.txt", 100, old);

        var scan = Walker.Scan(_root, new ScanOptions { CollectFiles = true });
        var ctx = Ctx();
        ctx.OldFileMinBytes = 1_000_000;
        var report = SuggestionEngine.Run(scan, null, ctx);

        var suggestion = Assert.Single(report.Suggestions.Where(s => s.Rule == "old-large-files"));
        Assert.Single(suggestion.Paths);
        Assert.Contains("old.iso", suggestion.Paths[0]);
        Assert.Equal(Risk.Medium, suggestion.Risk);
    }

    [Fact]
    public void EverySuggestionCarriesEvidenceAndMovesSomething()
    {
        Make("Downloads/old.msi", 4000, new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero));
        Make("temp/x.tmp", 2000);
        Make("p/node_modules/a/b.js", 30_000);
        Make("d1/x.dmp", 6000);

        var scan = Walker.Scan(_root, new ScanOptions { CollectFiles = true });
        var report = SuggestionEngine.Run(scan, null, Ctx());

        Assert.NotEmpty(report.Suggestions);
        foreach (var s in report.Suggestions)
        {
            Assert.True(s.Bytes > 0, "a suggestion that frees nothing is noise");
            Assert.NotEmpty(s.Paths);
            Assert.False(string.IsNullOrWhiteSpace(s.Title));
            Assert.False(string.IsNullOrWhiteSpace(s.Why));
            Assert.False(string.IsNullOrWhiteSpace(s.IfWrong));
        }
        // low risk first
        var risks = report.Suggestions.Select(s => s.Risk).ToList();
        Assert.Equal(risks.OrderBy(r => r), risks);
        Assert.Equal(report.Suggestions.Where(s => s.Risk == Risk.Low).Sum(s => s.Bytes), report.ReclaimableLow);
    }

    [Fact]
    public void NothingIsProposedWhenNothingMatches()
    {
        Make("work/report.docx", 5000);
        var scan = Walker.Scan(_root, new ScanOptions { CollectFiles = true });
        var report = SuggestionEngine.Run(scan, null, Ctx());
        Assert.Empty(report.Suggestions);
        Assert.Equal(0, report.ReclaimableLow);
    }
}

public class SuggestionGroupingTests : IDisposable
{
    private readonly string _root;

    public SuggestionGroupingTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-group-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private void Make(string relative, int size)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
    }

    [Fact]
    public void NestedArtifactFoldersAreCountedOnce()
    {
        Make("a/node_modules/x.js", 10_000);
        Make("a/node_modules/dep/node_modules/y.js", 20_000);

        var scan = Walker.Scan(_root, new ScanOptions { CollectFiles = true });
        var report = SuggestionEngine.Run(scan, null, new SuggestionContext());

        var artifacts = report.Suggestions.Where(s => s.Rule == "build-artifacts").ToList();
        Assert.Single(artifacts);
        Assert.Equal(30_000, artifacts[0].Bytes);
    }

    [Fact]
    public void GroupsRollUpPerRuleWithOneLineEach()
    {
        Make("a/node_modules/x.js", 10_000);
        Make("b/node_modules/y.js", 20_000);
        Make("c/target/z.bin", 5_000);

        var scan = Walker.Scan(_root, new ScanOptions { CollectFiles = true });
        var report = SuggestionEngine.Run(scan, null, new SuggestionContext());

        var group = Assert.Single(report.Groups);
        Assert.Equal("build-artifacts", group.Rule);
        Assert.Equal(3, group.Items.Count);
        Assert.Equal(35_000, group.Bytes);
        Assert.Contains("3 ×", group.Title);
    }
}
