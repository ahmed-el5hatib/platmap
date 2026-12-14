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
    public static void Main(string[] args)
    {
        RootArg = args.FirstOrDefault(a => !a.StartsWith("--"));
        Log.Info("start: " + string.Join(" ", args));
        ViewArg = args.FirstOrDefault(a => a.StartsWith("--view="))?.Substring(7) ?? "map";
        SearchArg = args.FirstOrDefault(a => a.StartsWith("--search="))?.Substring(9);
        DumpA11y = args.Contains("--a11y-dump");
        AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace().StartWithClassicDesktopLifetime(args);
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
