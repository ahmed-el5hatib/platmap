using System.Text;

namespace Platmap.Core;

/// <summary>
/// One plain text log the user can find and send. Appends a line at a time, rotates
/// itself at a size limit so it can never fill a drive, and never throws: a log that
/// takes the app down with it is worse than no log.
/// </summary>
public sealed class LogFile
{
    public static readonly string[] Levels = { "debug", "info", "warn", "error", "off" };

    private readonly object _gate = new();
    private readonly string _path;
    private readonly long _maxBytes;
    private readonly int _keep;
    private readonly string _level;

    public LogFile(string path, string level = "info", long maxBytes = 2_000_000, int keep = 2)
    {
        _path = path;
        _level = Levels.Contains(level) ? level : "info";
        _maxBytes = Math.Max(4096, maxBytes);
        _keep = Math.Max(1, keep);
    }

    public string FilePath => _path;
    public static string DefaultPath => System.IO.Path.Combine(Settings.Folder, "platmap.log");

    private bool Wants(string level) =>
        _level != "off" && Array.IndexOf(Levels, level) >= Array.IndexOf(Levels, _level);

    public void Debug(string message) => Write("debug", message);
    public void Info(string message) => Write("info", message);
    public void Warn(string message) => Write("warn", message);
    public void Error(string message, Exception? ex = null) =>
        Write("error", ex is null ? message : message + " | " + ex.GetType().Name + ": " + ex.Message);

    public void Write(string level, string message)
    {
        if (!Wants(level)) return;
        var line = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ") + " " + level.ToUpperInvariant().PadRight(5) + " " + message;
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path)!);
                RotateIfNeeded();
                using var stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                var bytes = Encoding.UTF8.GetBytes(line + Environment.NewLine);
                stream.Write(bytes, 0, bytes.Length);
            }
        }
        catch
        {
            // A log that cannot be written must not stop the work it was describing.
        }
    }

    private void RotateIfNeeded()
    {
        var info = new FileInfo(_path);
        if (!info.Exists || info.Length < _maxBytes) return;
        for (int i = _keep; i >= 1; i--)
        {
            var from = i == 1 ? _path : _path + "." + (i - 1);
            var to = _path + "." + i;
            if (!File.Exists(from)) continue;
            File.Move(from, to, overwrite: true);
        }
    }

    /// <summary>The files this log owns, newest first, for a "send me the log" button.</summary>
    public IReadOnlyList<string> Files()
    {
        var list = new List<string>();
        if (File.Exists(_path)) list.Add(_path);
        for (int i = 1; i <= _keep; i++)
        {
            var older = _path + "." + i;
            if (File.Exists(older)) list.Add(older);
        }
        return list;
    }
}
