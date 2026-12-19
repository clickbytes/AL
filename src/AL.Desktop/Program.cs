using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace AL.Desktop;

internal static class Program
{
    internal static long MainTick { get; private set; }

    [STAThread]
    private static int Main(string[] args)
    {
        MainTick = Stopwatch.GetTimestamp();
        if (args is ["--probe", _])
            Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", Guid.NewGuid().ToString("N"));
        var builder = AppBuilder.Configure<DesktopApp>().UseWin32().UseSkia();
        return builder.StartWithClassicDesktopLifetime(args);
    }
}

internal sealed class DesktopApp : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = desktop.Args switch
            {
                ["--self-test" or "--probe", var report] => DesktopProbe.Window(desktop, desktop.Args[0] == "--probe", report),
                ["--lifecycle", "create" or "hold" or "return" or "watch" or "takeover", var report] => LifecycleProbe.Window(desktop, desktop.Args[1], report),
                ["--preview", var image] => PreviewProbe.Window(desktop, image),
                ["--perf", "start" or "echo" or "idle", var report] => PerformanceProbe.Window(desktop, desktop.Args[1], report),
                _ => new TerminalWindow()
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
