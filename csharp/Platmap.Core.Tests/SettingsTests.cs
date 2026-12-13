using Platmap.Core;
using Xunit;

namespace Platmap.Core.Tests;

public class SettingsTests : IDisposable
{
    private readonly string _dir;

    public SettingsTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "platmap-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private string File_ => Path.Combine(_dir, "settings.json");

    [Fact]
    public void MissingFileGivesTheDefaults()
    {
        var settings = Settings.Load(File_);
        Assert.Null(settings.StartFolder);
        Assert.Equal(200, settings.SearchResults);
        Assert.Equal("info", settings.LogLevel);
        Assert.Empty(settings.Protected);
        Assert.Null(settings.LoadWarning);
        Assert.False(settings.FirstRunDone);
    }

    [Fact]
    public void SaveAndLoadRoundTrip()
    {
        var settings = new Settings
        {
            StartFolder = "/home/someone",
            SearchResults = 50,
            LogLevel = "warn",
            FirstRunDone = true,
            Protected = { "/home/someone/photos" },
            Excluded = { "/home/someone/cache" },
        };
        settings.Save(File_);

        var read = Settings.Load(File_);
        Assert.Equal("/home/someone", read.StartFolder);
        Assert.Equal(50, read.SearchResults);
        Assert.Equal("warn", read.LogLevel);
        Assert.Contains("/home/someone/photos", read.Protected);
        Assert.Contains("/home/someone/cache", read.Excluded);
        Assert.True(read.FirstRunDone);
    }

    [Fact]
    public void ABrokenFileIsSetAsideAndTheAppStillStarts()
    {
        File.WriteAllText(File_, "{ this is not json");
        var settings = Settings.Load(File_);

        Assert.Equal(200, settings.SearchResults);
        Assert.NotNull(settings.LoadWarning);
        Assert.False(File.Exists(File_));
        Assert.Single(Directory.GetFiles(_dir, "settings.json.broken-*"));
    }

    [Fact]
    public void ValuesOutsideTheRangeAreBroughtBack()
    {
        var settings = new Settings { SearchResults = 99_999, LogLevel = "shout" }.Normalised();
        Assert.Equal(1000, settings.SearchResults);
        Assert.Equal("info", settings.LogLevel);

        Assert.Equal(10, new Settings { SearchResults = -5 }.Normalised().SearchResults);
    }

    [Fact]
    public void TheSameFolderIsNotStoredTwice()
    {
        var settings = new Settings { Protected = { "/a/b", "/a/b", "  /a/b  ", "" } }.Normalised();
        Assert.Single(settings.Protected);
        Assert.Equal("/a/b", settings.Protected[0]);
    }
}

public class LogFileTests : IDisposable
{
    private readonly string _dir;

    public LogFileTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "platmap-log-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void LinesCarryTheirTimeAndLevel()
    {
        var path = Path.Combine(_dir, "platmap.log");
        var log = new LogFile(path);
        log.Info("scanned /usr");
        log.Warn("two folders unreadable");

        var lines = File.ReadAllLines(path);
        Assert.Equal(2, lines.Length);
        Assert.Contains(" INFO ", lines[0]);
        Assert.EndsWith("scanned /usr", lines[0]);
        Assert.Contains(" WARN ", lines[1]);
    }

    [Fact]
    public void TheLevelKeepsQuietLinesOut()
    {
        var path = Path.Combine(_dir, "platmap.log");
        var log = new LogFile(path, level: "warn");
        log.Debug("noise");
        log.Info("more noise");
        log.Error("this one counts");

        var lines = File.ReadAllLines(path);
        Assert.Single(lines);
        Assert.Contains("this one counts", lines[0]);
    }

    [Fact]
    public void TheLogRotatesInsteadOfGrowingForever()
    {
        var path = Path.Combine(_dir, "platmap.log");
        var log = new LogFile(path, maxBytes: 4096, keep: 2);
        for (int i = 0; i < 400; i++) log.Info("line " + i + " " + new string('x', 40));

        Assert.True(new FileInfo(path).Length < 8192, "the live log stayed near its limit");
        Assert.True(File.Exists(path + ".1"), "an older log was kept");
        Assert.False(File.Exists(path + ".3"), "no more than the kept count");
    }

    [Fact]
    public void AnUnwritableLogDoesNotThrow()
    {
        var log = new LogFile(Path.Combine(_dir, "nope", "\0bad", "platmap.log"));
        log.Info("this cannot be written anywhere");
        Assert.Empty(log.Files());
    }

    [Fact]
    public void TheSecondPaneAndItsFolderAreRemembered()
    {
        var path = Path.Combine(Path.GetTempPath(), "platmap-settings-" + Guid.NewGuid().ToString("N") + ".json");

        new Settings { SplitView = true, SplitFolder = "/home/someone/inbox" }.Save(path);
        var read = Settings.Load(path);

        Assert.True(read.SplitView);
        Assert.Equal("/home/someone/inbox", read.SplitFolder);
        File.Delete(path);
    }

    [Fact]
    public void ASecondPaneOffByDefault()
    {
        Assert.False(Settings.Load(Path.Combine(Path.GetTempPath(), "platmap-nothing-" + Guid.NewGuid().ToString("N") + ".json")).SplitView);
    }

    [Fact]
    public void FoldersFirstIsRemembered()
    {
        var path = Path.Combine(Path.GetTempPath(), "platmap-settings-" + Guid.NewGuid().ToString("N") + ".json");

        var settings = new Settings { FoldersFirst = true };
        settings.Save(path);

        Assert.True(Settings.Load(path).FoldersFirst);
        File.Delete(path);
    }
}
