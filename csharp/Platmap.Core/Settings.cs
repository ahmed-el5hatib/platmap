using System.Text.Json;
using System.Text.Json.Serialization;

namespace Platmap.Core;

/// <summary>
/// The few choices the app keeps between runs, in one small JSON file next to the
/// log. Loading never throws: a missing file gives the defaults, and a file that
/// cannot be read is set aside (renamed, never deleted) so the app still starts.
/// </summary>
public sealed class Settings
{
    /// <summary>Where the app opens when it is not told a folder on the command line.</summary>
    public string? StartFolder { get; set; }

    /// <summary>Folders never proposed for cleanup, whatever a rule thinks.</summary>
    public List<string> Protected { get; set; } = new();

    /// <summary>Folders left out of scans entirely.</summary>
    public List<string> Excluded { get; set; } = new();

    /// <summary>How many search results the window asks for.</summary>
    public int SearchResults { get; set; } = 200;

    /// <summary>Keep folders above files in the folder view, whatever the sort column.</summary>
    public bool FoldersFirst { get; set; }

    /// <summary>Show a second folder beside the folder view, to move things into.</summary>
    public bool SplitView { get; set; }

    /// <summary>The folder the second pane was last showing.</summary>
    public string? SplitFolder { get; set; }

    public string LogLevel { get; set; } = "info";

    /// <summary>False until the first-run note has been read and dismissed.</summary>
    public bool FirstRunDone { get; set; }

    [JsonIgnore]
    public string? LoadWarning { get; private set; }

    public static string Folder
    {
        get
        {
            if (OperatingSystem.IsWindows())
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Platmap");
            var state = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
            if (!string.IsNullOrWhiteSpace(state)) return Path.Combine(state!, "platmap");
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state", "platmap");
        }
    }

    public static string DefaultPath => Path.Combine(Folder, "settings.json");

    public static Settings Load() => Load(DefaultPath);

    public static Settings Load(string path)
    {
        var settings = new Settings();
        try
        {
            if (!File.Exists(path)) return settings.Normalised();
            var json = File.ReadAllText(path);
            var read = JsonSerializer.Deserialize<Settings>(json, JsonOptions);
            if (read is null)
            {
                settings.LoadWarning = "settings file was empty; using defaults";
                return settings.Normalised();
            }
            read.LoadWarning = null;
            return read.Normalised();
        }
        catch (Exception ex)
        {
            var aside = path + ".broken-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
            try { File.Move(path, aside, overwrite: true); }
            catch { /* leaving the broken file where it is beats failing to start */ }
            settings.LoadWarning = "settings file could not be read (" + ex.GetType().Name + "); the old one was kept as " + Path.GetFileName(aside);
            return settings.Normalised();
        }
    }

    /// <summary>Brings every value into the range the app can actually use.</summary>
    public Settings Normalised()
    {
        SearchResults = Math.Clamp(SearchResults, 10, 1000);
        LogLevel = LogFile.Levels.Contains(LogLevel.ToLowerInvariant()) ? LogLevel.ToLowerInvariant() : "info";
        Protected = Clean(Protected);
        Excluded = Clean(Excluded);
        if (string.IsNullOrWhiteSpace(StartFolder)) StartFolder = null;
        return this;
    }

    private static List<string> Clean(List<string>? paths) =>
        (paths ?? new List<string>())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>Writes to a temporary file first, then moves it into place: a crash mid-save cannot leave half a settings file.</summary>
    public void Save() => Save(DefaultPath);

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, JsonOptions));
        File.Move(temp, path, overwrite: true);
    }

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
}
