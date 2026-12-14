using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Platmap.Core;

/// <summary>
/// What this copy of the app can see and do on the machine it just landed on, written as plain
/// text a person can read and send. It is built to answer when the window never opens, so it
/// touches nothing in the UI toolkit and never throws: every check is caught and turned into a
/// sentence.
/// </summary>
public static class Doctor
{
    public sealed record Result(string Text, IReadOnlyList<string> Problems, string LogPath);

    public const string FileName = "platmap-doctor.txt";

    /// <param name="root">The folder to scan. Null means the folder the app would open.</param>
    /// <param name="logFolder">Where to write the report. Null means next to the app.</param>
    /// <param name="stateFolder">Where the app keeps its log and settings. Null means the real one.</param>
    public static Result Run(string? root = null, string? logFolder = null, string? stateFolder = null)
    {
        var state = string.IsNullOrWhiteSpace(stateFolder) ? Settings.Folder : stateFolder!;
        var problems = new List<string>();
        var body = new StringBuilder();

        body.AppendLine("Platmap doctor");
        body.AppendLine("run at        " + DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"));
        body.AppendLine();

        body.AppendLine("What this build is");
        foreach (var line in EnvironmentLines()) body.AppendLine(line);
        body.AppendLine();

        // ---- what it can write -------------------------------------------------
        body.AppendLine("What it can write");
        var (stateOk, stateWhy) = CanWrite(state);
        body.AppendLine("  state folder  " + state + " (" + (stateOk ? "writable" : "cannot be written: " + stateWhy) + ")");
        if (!stateOk)
            problems.Add("The app cannot write its own folder at " + state + ": " + stateWhy +
                         ". To fix: give the account that runs Platmap permission to write there, or set XDG_STATE_HOME to a folder it can write.");

        var settingsPath = Path.Combine(state, "settings.json");
        var settings = Settings.Load(settingsPath);
        body.AppendLine("  settings      " + settingsPath + " (" +
                        (settings.LoadWarning is null ? (File.Exists(settingsPath) ? "read" : "not there yet, the defaults are used") : "could not be read: " + settings.LoadWarning) + ")");

        var logPath = Path.Combine(state, "platmap.log");
        var logBefore = Length(logPath);
        new LogFile(logPath, "info").Info("doctor: wrote this line to prove the log can be written");
        var logAfter = Length(logPath);
        var logOk = logAfter > logBefore;
        body.AppendLine("  app log       " + logPath + " (" + (logOk ? "wrote to it, " + Units.Human(logAfter) + " now" : "could not be written") + ")");
        if (!logOk)
            problems.Add("The app's log at " + logPath + " could not be written, so nothing will be recorded when something goes wrong.");
        body.AppendLine();

        // ---- what disks it can see ---------------------------------------------
        body.AppendLine("What disks it can see");
        var drives = 0;
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                // On Unix the kernel's own file systems are listed as drives; a person has no
                // such disk, so they are left out of the list and out of the count.
                if (IsPseudo(drive)) continue;
                drives++;
                body.AppendLine("  " + Describe(drive));
            }
        }
        catch (Exception ex)
        {
            var why = Failures.Describe(ex).Sentence;
            body.AppendLine("  the drives could not be listed: " + why);
            problems.Add("The app could not list this machine's drives: " + why);
        }
        body.AppendLine("  drives seen   " + drives);
        if (drives == 0)
            problems.Add("No drives were found, so there is nothing for the app to show.");
        body.AppendLine();

        // ---- what it saw when it scanned ---------------------------------------
        var scanRoot = string.IsNullOrWhiteSpace(root) ? DefaultRoot(settings) : root!;
        body.AppendLine("What it saw when it scanned");
        body.AppendLine("  folder        " + scanRoot + (string.IsNullOrWhiteSpace(root) ? " (the folder the app would open)" : "") +
                        " - a big drive takes a minute, so let it finish");
        try
        {
            var denied = new List<string>();
            var watch = Stopwatch.StartNew();
            var scan = Walker.Scan(scanRoot, new ScanOptions
            {
                Threads = Math.Max(1, Environment.ProcessorCount),
                OnDenied = p => { lock (denied) if (denied.Count < 20) denied.Add(p); },
            });
            watch.Stop();
            body.AppendLine("  read          " + Count(scan.FileCount, "file") + " in " + Count(scan.Folders, "folder") + ", " +
                            Units.Human(scan.Root.Bytes) + ", in " + scan.Seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s");
            if (denied.Count > 0)
                body.AppendLine("  unreadable    " + Count(denied.Count, "folder") + " it could not open, first: " + denied[0]);
            else
                body.AppendLine("  unreadable    none");
        }
        catch (Exception ex)
        {
            var why = Failures.Describe(ex, scanRoot, "changed").Sentence;
            body.AppendLine("  could not scan: " + why);
            problems.Add("The folder " + scanRoot + " could not be read: " + why);
        }
        body.AppendLine();

        // ---- the verdict --------------------------------------------------------
        body.AppendLine("What is wrong");
        if (problems.Count == 0)
        {
            body.AppendLine("  nothing: this build has everything it needs to start.");
        }
        else
        {
            for (var i = 0; i < problems.Count; i++)
                body.AppendLine("  " + (i + 1) + ". " + problems[i]);
        }
        body.AppendLine();

        var path = PickFolder(logFolder);
        body.AppendLine("Where this report went");
        body.AppendLine("  " + (path.Length > 0 ? path : "nowhere: no folder would take it"));
        body.AppendLine("  The app's own log is " + logPath + ". If the window never opens, send both files.");
        body.AppendLine();

        var text = body.ToString();
        if (path.Length > 0)
        {
            try { File.WriteAllText(path, text); }
            catch (Exception ex)
            {
                problems.Add("The report could not be written to " + path + ": " + Failures.Describe(ex).Sentence);
                path = "";
            }
        }
        return new Result(text, problems, path);
    }

    /// <summary>The machine's own facts, in the same words in the report and in a crash file.</summary>
    public static IReadOnlyList<string> EnvironmentLines()
    {
        var app = AppPath();
        var version = Version(app);
        return new List<string>
        {
            "  app file      " + app + (File.Exists(app) ? "" : " (not there)"),
            "  app folder    " + AppContext.BaseDirectory,
            "  version       " + version,
            "  runtime       " + RuntimeInformation.FrameworkDescription + " - " +
                (SelfContained() ? "self-contained, the runtime ships in this folder" : "this build needs .NET 8 installed on the machine"),
            "  system        " + RuntimeInformation.OSDescription + ", " + RuntimeInformation.OSArchitecture + ", " +
                (Environment.Is64BitProcess ? "64-bit process" : "32-bit process"),
            "  language      " + (CultureInfo.CurrentCulture.Name.Length > 0
                ? CultureInfo.CurrentCulture.Name
                : "no culture data in this build (it runs culture-invariant)") + ", time zone " + TimeZoneInfo.Local.Id,
        };
    }

    public static string AppPath() =>
        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "platmap");

    public static string Version(string app)
    {
        try
        {
            var stamped = typeof(Doctor).Assembly
                .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
                .FirstOrDefault()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(stamped))
            {
                var shown = stamped!.Split('+')[0];
                return shown.Contains("-dev", StringComparison.OrdinalIgnoreCase)
                    ? shown + " (a build that was not stamped with a release number)"
                    : shown;
            }
        }
        catch
        {
            // Fall through to the file's own version.
        }
        try
        {
            var info = FileVersionInfo.GetVersionInfo(app);
            var shown = info.ProductVersion ?? info.FileVersion;
            if (!string.IsNullOrWhiteSpace(shown))
                return shown.Contains("-dev", StringComparison.OrdinalIgnoreCase)
                    ? shown + " (a build that was not stamped with a release number)"
                    : shown;
        }
        catch
        {
            // A version that cannot be read is not worth a problem line of its own.
        }
        return "unknown";
    }

    public static bool SelfContained()
    {
        var folder = AppContext.BaseDirectory;
        return File.Exists(Path.Combine(folder, "coreclr.dll"))
            || File.Exists(Path.Combine(folder, "libcoreclr.so"))
            || File.Exists(Path.Combine(folder, "libcoreclr.dylib"));
    }

    private static string DefaultRoot(Settings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.StartFolder) && Directory.Exists(settings.StartFolder))
            return settings.StartFolder!;
        if (OperatingSystem.IsWindows())
        {
            var drive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:") + "\\";
            if (Directory.Exists(drive)) return drive;
        }
        return "/";
    }

    private static readonly HashSet<string> PseudoFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        "proc", "sysfs", "devpts", "devtmpfs", "cgroup", "cgroup2fs", "udev", "securityfs",
        "debugfs", "tracefs", "pstore", "binfmt_misc", "mqueue", "hugetlbfs", "configfs",
        "fusectl", "nsfs", "autofs", "rpc_pipefs", "selinuxfs", "efivarfs",
    };

    private static bool IsPseudo(DriveInfo drive)
    {
        try { return drive.IsReady && PseudoFormats.Contains(drive.DriveFormat); }
        catch { return false; }
    }

    private static string Describe(DriveInfo drive)
    {
        try
        {
            var kind = drive.DriveType switch
            {
                DriveType.Fixed => "fixed",
                DriveType.Removable => "removable",
                DriveType.Network => "network",
                DriveType.CDRom => "disc",
                DriveType.Ram => "memory",
                _ => "unknown kind",
            };
            if (!drive.IsReady)
                return drive.Name + " " + kind + ", not ready (no disc, or nothing plugged in)";
            return drive.Name + " " + kind + ", " + drive.DriveFormat + ", " +
                   Units.Human(drive.AvailableFreeSpace) + " free of " + Units.Human(drive.TotalSize);
        }
        catch (Exception ex)
        {
            return drive.Name + " could not be read: " + ex.Message;
        }
    }

    private static (bool Ok, string? Why) CanWrite(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, "platmap-probe-" + Guid.NewGuid().ToString("N")[..8] + ".tmp");
            File.WriteAllText(probe, "probe");
            var back = File.ReadAllText(probe);
            File.Delete(probe);
            return back == "probe" ? (true, null) : (false, "the file it wrote could not be read back");
        }
        catch (Exception ex)
        {
            return (false, Failures.Describe(ex, folder, "changed").Sentence);
        }
    }

    private static string Count(long n, string noun) =>
        n.ToString("N0", CultureInfo.InvariantCulture) + " " + noun + (n == 1 ? "" : "s");

    private static long Length(string path)
    {
        try { return new FileInfo(path).Exists ? new FileInfo(path).Length : 0; }
        catch { return 0; }
    }

    /// <summary>Next to the app first, then its own folder, then the temporary folder.</summary>
    private static string PickFolder(string? logFolder)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(logFolder)) candidates.Add(logFolder!);
        candidates.Add(AppContext.BaseDirectory);
        candidates.Add(Settings.Folder);
        candidates.Add(Path.GetTempPath());
        foreach (var folder in candidates)
            if (CanWrite(folder).Ok)
                return Path.Combine(folder, FileName);
        return "";
    }
}

/// <summary>
/// The one thing that gets written when the app dies before it can show anything: the exception
/// and the same machine facts the doctor prints, in a file next to the app.
/// </summary>
public static class CrashLog
{
    public static string Write(Exception ex, string? note = null, string? folder = null)
    {
        var text = new StringBuilder();
        text.AppendLine("Platmap stopped before it could finish starting");
        text.AppendLine("when          " + DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"));
        if (!string.IsNullOrWhiteSpace(note)) text.AppendLine("where         " + note);
        text.AppendLine();
        text.AppendLine("What this build is");
        foreach (var line in Doctor.EnvironmentLines()) text.AppendLine(line);
        text.AppendLine();
        text.AppendLine("What went wrong");
        text.AppendLine(ex.ToString());
        text.AppendLine();
        text.AppendLine("Run the doctor for the same machine facts plus what it can see and write:");
        text.AppendLine("  platmap.exe --doctor");

        var name = "platmap-crash-" + DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss") + ".txt";
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(folder)) candidates.Add(folder!);
        candidates.Add(AppContext.BaseDirectory);
        candidates.Add(Settings.Folder);
        candidates.Add(Path.GetTempPath());
        foreach (var candidate in candidates)
        {
            try
            {
                Directory.CreateDirectory(candidate);
                var path = Path.Combine(candidate, name);
                File.WriteAllText(path, text.ToString());
                return path;
            }
            catch
            {
                // Next candidate.
            }
        }
        return "";
    }
}
