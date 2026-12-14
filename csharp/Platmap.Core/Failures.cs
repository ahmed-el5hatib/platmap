namespace Platmap.Core;

/// <summary>
/// Turns what the file system throws into a sentence a person can act on. The rule:
/// say what happened, say that nothing was lost, and say what to do next.
/// </summary>
public static class Failures
{
    public const string DiskFull = "the drive is full";
    public const string NoPermission = "the folder does not allow changes";
    public const string Gone = "the file or folder is no longer there";
    public const string DifferentDrive = "the bin is on a different drive";
    public const string Locked = "another program has the file open";

    /// <summary>Short code for tests and logs, and the sentence for the screen.</summary>
    public static (string Code, string Sentence) Describe(Exception ex, string? path = null, string past = "moved", string noun = "move")
    {
        var where = string.IsNullOrWhiteSpace(path) ? "" : " (" + path + ")";
        switch (ex)
        {
            case UnauthorizedAccessException:
                return (NoPermission, "This folder does not allow changes" + where + ". Nothing was " + past + ". Try a folder you own, or run as administrator.");
            case FileNotFoundException or DirectoryNotFoundException:
                return (Gone, "That file or folder is gone" + where + ". Nothing was " + past + ".");
            case NotSupportedException:
                return (DifferentDrive, ex.Message + " Nothing was " + past + ".");
            case IOException io when IsDiskFull(io):
                return (DiskFull, "The drive is full" + where + ". Nothing was " + past + ". Free some space and try again.");
            case IOException io when IsSharing(io):
                return (Locked, "Another program is using that file" + where + ". Close it and try again. Nothing was " + past + ".");
            case IOException:
                return ("io", "The " + noun + " did not finish" + where + ": " + ex.Message + ". Nothing was " + past + ".");
            case InvalidOperationException:
                return ("refused", ex.Message);
            default:
                return ("other", "Something went wrong" + where + ": " + ex.Message + ". Nothing was " + past + ".");
        }
    }

    /// <summary>ERROR_DISK_FULL (0x80070070) on Windows, ENOSPC (28) elsewhere.</summary>
    public static bool IsDiskFull(IOException ex)
    {
        const int ErrorDiskFull = unchecked((int)0x80070070);
        const int ErrorHandleDiskFull = unchecked((int)0x80070027);
        const int Enospc = 28;
        return ex.HResult is ErrorDiskFull or ErrorHandleDiskFull or Enospc;
    }

    /// <summary>ERROR_SHARING_VIOLATION (0x80070020) and ERROR_LOCK_VIOLATION (0x80070021).</summary>
    public static bool IsSharing(IOException ex)
    {
        const int Sharing = unchecked((int)0x80070020);
        const int Lock = unchecked((int)0x80070021);
        return ex.HResult is Sharing or Lock;
    }
}
