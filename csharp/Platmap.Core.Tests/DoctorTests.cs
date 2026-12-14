using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class DoctorTests
{
    private static string TempFolder()
    {
        var path = Path.Combine(Path.GetTempPath(), "platmap-doctor-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void ItSaysWhatItCanSeeAndWriteAndWhereTheReportWent()
    {
        var root = TempFolder();
        var state = TempFolder();
        File.WriteAllText(Path.Combine(root, "a.txt"), "hello");

        var report = Doctor.Run(root, logFolder: state, stateFolder: state);

        Assert.Empty(report.Problems);
        Assert.Contains(root, report.Text);
        Assert.Contains("What it can write", report.Text);
        Assert.Contains("What disks it can see", report.Text);
        Assert.Contains("1 file in", report.Text);
        Assert.Contains("nothing: this build has everything it needs to start", report.Text);
        Assert.True(File.Exists(report.LogPath));
        Assert.Equal(report.Text, File.ReadAllText(report.LogPath));
        Assert.Equal(Doctor.FileName, Path.GetFileName(report.LogPath));
    }

    [Fact]
    public void AFolderThatIsNotThereIsAProblemInWords()
    {
        var state = TempFolder();
        var missing = Path.Combine(state, "not-here");

        var report = Doctor.Run(missing, logFolder: state, stateFolder: state);

        Assert.NotEmpty(report.Problems);
        Assert.Contains(missing, report.Problems[0]);
        Assert.DoesNotContain("nothing: this build", report.Text);
    }

    [Fact]
    public void AStateFolderThatCannotBeWrittenIsSaidInWords()
    {
        var root = TempFolder();
        var state = TempFolder();
        // A file where the folder should be: creating the folder can only fail.
        var blocked = Path.Combine(state, "blocked");
        File.WriteAllText(blocked, "not a folder");

        var report = Doctor.Run(root, logFolder: state, stateFolder: blocked);

        Assert.NotEmpty(report.Problems);
        Assert.Contains("cannot write its own folder", string.Join(" ", report.Problems));
        // The report itself still lands, in the folder it was given.
        Assert.True(File.Exists(Path.Combine(state, Doctor.FileName)));
    }

    [Fact]
    public void ACrashLeavesTheMachineFactsAndTheExceptionInAFile()
    {
        var folder = TempFolder();

        var path = CrashLog.Write(new InvalidOperationException("the window never opened"), "starting the window", folder);

        Assert.True(File.Exists(path));
        var text = File.ReadAllText(path);
        Assert.Contains("the window never opened", text);
        Assert.Contains("starting the window", text);
        Assert.Contains("What this build is", text);
        Assert.Contains("runtime", text);
    }
}
