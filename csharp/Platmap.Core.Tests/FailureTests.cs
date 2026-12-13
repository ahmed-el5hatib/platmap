using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class FailureTests
{
    [Fact]
    public void ADiskFullFailureSaysTheDriveIsFullAndThatNothingMoved()
    {
        var ex = new IOException("There is not enough space on the disk.") { HResult = unchecked((int)0x80070070) };
        var (code, sentence) = Failures.Describe(ex, @"C:\Users\me\big.iso");

        Assert.Equal(Failures.DiskFull, code);
        Assert.Contains("drive is full", sentence);
        Assert.Contains("Nothing was moved", sentence);
        Assert.Contains(@"C:\Users\me\big.iso", sentence);
    }

    [Fact]
    public void TheUnixDiskFullCodeIsRecognisedToo()
    {
        var ex = new IOException("No space left on device") { HResult = 28 };
        Assert.True(Failures.IsDiskFull(ex));
        Assert.Equal(Failures.DiskFull, Failures.Describe(ex).Code);
    }

    [Fact]
    public void APermissionFailureSaysSoInWordsAndSuggestsWhatToDo()
    {
        var (code, sentence) = Failures.Describe(new UnauthorizedAccessException("Access to the path is denied."), "/etc/thing");
        Assert.Equal(Failures.NoPermission, code);
        Assert.Contains("does not allow changes", sentence);
        Assert.Contains("Nothing was moved", sentence);
    }

    [Fact]
    public void AFileHeldOpenSaysAnotherProgramHasIt()
    {
        var ex = new IOException("The process cannot access the file") { HResult = unchecked((int)0x80070020) };
        Assert.Equal(Failures.Locked, Failures.Describe(ex).Code);
        Assert.Contains("Another program", Failures.Describe(ex).Sentence);
    }

    [Fact]
    public void AMissingFileSaysItIsGoneRatherThanShowingAnExceptionName()
    {
        var (code, sentence) = Failures.Describe(new FileNotFoundException("nope", "/tmp/x"));
        Assert.Equal(Failures.Gone, code);
        Assert.DoesNotContain("Exception", sentence);
    }
}
