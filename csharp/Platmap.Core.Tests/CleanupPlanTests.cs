using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class ProtectedFolderTests : IDisposable
{
    private readonly string _root;

    public ProtectedFolderTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-protect-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private string Make(string relative, int size = 8192)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Enumerable.Repeat((byte)7, size).ToArray());
        return path;
    }

    [Fact]
    public void AFileInsideAProtectedFolderIsNeverProposed()
    {
        // The protected copy is the newer one, so the keeper picks the other and the
        // protected file is the one that would have been proposed.
        var b = Make("copies/photo.jpg");
        var a = Make("keep/photo.jpg");
        File.SetLastWriteTimeUtc(b, DateTime.UtcNow.AddHours(-2));
        File.SetLastWriteTimeUtc(a, DateTime.UtcNow.AddHours(-1));
        var dupes = DuplicateFinder.Find(_root, new DupesOptions { MinBytes = 1 });
        Assert.True(dupes.TotalGroups > 0, "the two copies are found");

        var plan = CleanupPlan.FromDuplicates(dupes, protectedPaths: new[] { Path.Combine(_root, "keep") });

        Assert.DoesNotContain(plan.Items, i => i.Path.StartsWith(Path.Combine(_root, "keep"), StringComparison.Ordinal));
        Assert.Contains(plan.Skipped, s => s.Contains("protected folder"));
    }

    [Fact]
    public void WithoutTheProtectionTheSameFileWouldMove()
    {
        Make("keep/photo.jpg");
        Make("copies/photo.jpg");
        var dupes = DuplicateFinder.Find(_root, new DupesOptions { MinBytes = 1 });
        var plan = CleanupPlan.FromDuplicates(dupes);
        Assert.Single(plan.Items);
    }

    [Theory]
    [InlineData("/home/me/photos", "/home/me/photos", true)]
    [InlineData("/home/me/photos/2020/a.jpg", "/home/me/photos", true)]
    [InlineData("/home/me/photos-old/a.jpg", "/home/me/photos", false)]
    [InlineData("C:\\Users\\me\\Photos\\a.jpg", "C:\\Users\\me\\Photos", true)]
    public void UnderChecksTheFolderBoundary(string path, string folder, bool expected)
    {
        Assert.Equal(expected, CleanupPlan.IsUnder(path, folder));
    }
}

public class BinOpeningTests : IDisposable
{
    private readonly string _root;

    public BinOpeningTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "platmap-binopen-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { File.SetUnixFileMode(_root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); } catch { }
        try { Directory.Delete(_root, true); } catch { }
    }

    [Fact]
    public void AWritableFolderOpensABin()
    {
        Assert.True(Bin.TryOpen(_root, out var bin, out var problem));
        Assert.NotNull(bin);
        Assert.Null(problem);
        Assert.True(Directory.Exists(bin!.BinPath));
    }

    [Fact]
    public void AFolderThatRefusesWritesIsASentenceNotACrash()
    {
        if (OperatingSystem.IsWindows()) return;   // needs unix permissions
        File.SetUnixFileMode(_root, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        Assert.False(Bin.TryOpen(_root, out var bin, out var problem));
        Assert.Null(bin);
        Assert.NotNull(problem);
        Assert.Contains("does not allow changes", problem);
        Assert.Contains("Nothing was moved", problem);
    }
}
