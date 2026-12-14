using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Platmap.Core;
using System.Diagnostics;

namespace Platmap.Desktop;

internal static class Program
{
    public static string? RootArg;
    public static string ViewArg = "map";
    public static string? SearchArg;
    public static bool DumpA11y;
    public static Settings Settings = Settings.Load();
    public static LogFile Log = new(LogFile.DefaultPath, Settings.Load().LogLevel);

    [STAThread]
    public static int Main(string[] args)
    {
        RootArg = args.FirstOrDefault(a => !a.StartsWith("--"));
        ViewArg = args.FirstOrDefault(a => a.StartsWith("--view="))?.Substring(7) ?? "map";
        SearchArg = args.FirstOrDefault(a => a.StartsWith("--search="))?.Substring(9);
        DumpA11y = args.Contains("--a11y-dump");

        // The doctor answers with the window never opening, so it runs before the toolkit is
        // touched and before the log is relied on for anything.
        if (args.Contains("--doctor"))
        {
            var report = Doctor.Run(RootArg);
            try { Console.Out.Write(report.Text); } catch { /* a window-less build has no console */ }
            Log.Info("doctor: wrote " + (report.LogPath.Length > 0 ? report.LogPath : "no file") + ", " + report.Problems.Count + " problems");
            return report.Problems.Count == 0 ? 0 : 1;
        }

        // Whatever goes wrong after this point leaves a file behind: if the window never appears,
        // that file is the only thing that can say why.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Info("crash file: " + CrashLog.Write(e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString() ?? "unknown failure"), "the app stopped"));
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Warn("crash file: " + CrashLog.Write(e.Exception, "a background task failed"));
            e.SetObserved();
        };

        Log.Info("start: " + string.Join(" ", args));
        try
        {
            AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace().StartWithClassicDesktopLifetime(args);
            return 0;
        }
        catch (Exception ex)
        {
            var file = CrashLog.Write(ex, "starting the window");
            Log.Error("could not start the window" + (file.Length > 0 ? "; wrote " + file : ""), ex);
            try { Console.Error.WriteLine("Platmap could not start: " + ex.Message + (file.Length > 0 ? Environment.NewLine + "What happened was written to " + file : "")); } catch { }
            return 1;
        }
    }
}

public sealed class App : Application
{
    public override void Initialize() => Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
