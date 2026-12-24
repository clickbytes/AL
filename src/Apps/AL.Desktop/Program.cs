using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace AL.Desktop;

internal static class Program
{
    internal static long MainTick { get; private set; }

    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--dev-stress", ..]) return StressRunner.Run(args);
        if (args is ["--extension-probe", _] && !AL.Session.Contracts.PreviewFeatures.ExtensionsEnabled)
            return 2;
        MainTick = Stopwatch.GetTimestamp();
        AppDomain.CurrentDomain.UnhandledException += (_, failure) =>
        {
            if (failure.ExceptionObject is Exception exception)
                UiFailureReporter.Record(exception, "Unhandled exception");
        };
        if (args is ["--self-test" or "--probe" or "--vim-probe" or "--workspace-probe" or "--snapshot-probe" or "--cli-probe" or "--extension-probe", _]
            or ["--perf", "contention", _])
            Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", Guid.NewGuid().ToString("N"));
        // After the probes have their instance, so that they never write into the user's log. These get theirs from the
        // caller, and refuse to run without it.
        if (args is not ["--preview" or "--lifecycle" or "--perf", ..] ||
            Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) && instance != Guid.Empty)
            UiFailureReporter.LogTo(DesktopFailureLog.Open());
        var builder = AppBuilder.Configure<DesktopApp>().UseWin32().UseSkia();
        return ProbeVerdict.Apply(args, builder.StartWithClassicDesktopLifetime(args));
    }
}

internal sealed class DesktopApp : Application
{
    public override void Initialize()
    {
        Dispatcher.UIThread.UnhandledException += (_, failure) =>
        {
            failure.Handled = true;
            UiFailureReporter.ReportUnhandled(failure.Exception, "UI dispatcher");
        };
        // Here and not in Main, so that the headless test application observes them too.
        TaskScheduler.UnobservedTaskException += (_, failure) =>
        {
            failure.SetObserved();
            UiFailureReporter.ReportUnhandled(failure.Exception, "Background task");
        };
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        PopupChrome.Install(this);
        FieldChrome.Install(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnLastWindowClose;
            if (desktop.Args is null or []) _ = Task.Run(TerminalArchiveMaintenance.Purge);
            desktop.MainWindow = desktop.Args switch
            {
                ["--self-test" or "--probe", var report] => DesktopProbe.Window(desktop, desktop.Args[0] == "--probe", report),
                ["--lifecycle", "create" or "hold" or "return" or "watch" or "takeover", var report] => LifecycleProbe.Window(desktop, desktop.Args[1], report),
                ["--vim-probe", var report] => VimProbe.Window(desktop, report),
                ["--extension-probe", var report] => ExtensionProbe.Window(desktop, report),
                ["--cli-probe", var report] => CliLaunchProbe.Window(desktop, report),
                ["--snapshot-probe", var report] => WorkspaceSnapshotProbe.Window(desktop, report),
                ["--workspace-probe", var report] => PaneWorkspaceProbe.Window(desktop, report),
                ["--preview", var image] => PreviewProbe.Window(desktop, image),
                ["--perf", "listing", var report] when File.Exists(Path.Combine(AppContext.BaseDirectory, "AL.SessionProbe.exe")) => ListingProbe.Window(desktop, report),
                ["--perf", "contention", var report] => ContentionProbe.Window(desktop, report),
                ["--perf", "start" or "echo" or "idle", var report] => PerformanceProbe.Window(desktop, desktop.Args[1], report),
                [] or null => TerminalWindow.StartupWindow(),
                ["--host-browser"] => TerminalWindow.HostWindow(),
                _ => new TerminalWindow()
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
