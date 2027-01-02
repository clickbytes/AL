using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace AL.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--dev-stress", ..]) return StressRunner.Run(args);
        if (args is ["--extension-probe" or "--cli-probe", _])
            return 2;
        AppDomain.CurrentDomain.UnhandledException += (_, failure) =>
        {
            if (failure.ExceptionObject is Exception exception)
                UiFailureReporter.Record(exception, "Unhandled exception");
        };
        if (args is ["--self-test" or "--probe" or "--vim-probe" or "--snapshot-probe", _])
            Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", Guid.NewGuid().ToString("N"));
        // After the probes have their instance, so that they never write into the user's log. The preview gets its from
        // the caller, and refuses to run without it.
        if (args is not ["--preview", ..] ||
            Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) && instance != Guid.Empty)
            UiFailureReporter.LogTo(DesktopFailureLog.Open());
        // Only a start without arguments takes part. Probes, the preview and the stress runner stay on their own.
        using var single = args.Length == 0 ? SingleInstance.Claim(InstanceName.Current()) : null;
        if (single is { HandedOver: true }) return 0;
        var builder = AppBuilder.Configure(() => new DesktopApp { Instance = single }).UseWin32().UseSkia();
        return ProbeVerdict.Apply(args, builder.StartWithClassicDesktopLifetime(args));
    }
}

internal sealed partial class DesktopApp : Application
{
    /// <summary>The place of a plain start among the processes of the user, or null for any other start.</summary>
    internal SingleInstance? Instance { get; init; }
    internal AppServices Services => field ??= new();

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
            // Before any window: every kind of start below opens one.
            desktop.Exit += ServiceComposition.Run(Services);
            if (desktop.Args is null or []) _ = Task.Run(TerminalArchiveMaintenance.Purge);
            desktop.MainWindow = desktop.Args switch
            {
                ["--self-test" or "--probe", var report] => DesktopProbe.Window(desktop, desktop.Args[0] == "--probe", report),
                ["--vim-probe", var report] => VimProbe.Window(desktop, report),
                ["--snapshot-probe", var report] => WorkspaceSnapshotProbe.Window(desktop, report),
                ["--preview", var image] => PreviewProbe.Window(desktop, image),
                [] or null => TerminalWindow.StartupWindow(),
                _ => AdditionalWindow(desktop)
            };
            if (Instance is not null) Serve(desktop, Instance);
        }
        base.OnFrameworkInitializationCompleted();
    }

    private static Window AdditionalWindow(IClassicDesktopStyleApplicationLifetime desktop)
    {
        Window? window = null;
        TryCreateLabWindow(desktop, ref window);
        return window ?? new TerminalWindow();
    }

    // Only the private recovery build adds an implementation. The compiler omits this call in the published app.
    static partial void TryCreateLabWindow(IClassicDesktopStyleApplicationLifetime desktop, ref Window? window);

    private void Serve(IClassicDesktopStyleApplicationLifetime desktop, SingleInstance instance)
    {
        instance.Serve(async caller => await Dispatcher.UIThread.InvokeAsync(
            () => !caller.IsCancellationRequested && OpenWindow()));
        // On its own for now: it takes over once the other has ended. The mutex belongs to this thread, as in Claim.
        if (!instance.Elected) DispatcherTimer.Run(instance.SeekElection, TimeSpan.FromSeconds(2));
        if (instance.Notice is not { } notice || desktop.MainWindow is not TerminalWindow first) return;
        first.Notify(notice, NoticeSeverity.Warning);
        // Reopening the last session can replace this window with the one that holds the session.
        first.Closed += (_, _) =>
        {
            if (desktop.MainWindow is TerminalWindow next && next != first) next.Notify(notice, NoticeSeverity.Warning);
        };
    }

    // The same window as New window opens. False once every window is closing: AL is ending then.
    private bool OpenWindow()
    {
        if (WorkspaceWindowRegistry.OpenWindows().All(window => window.IsClosing)) return false;
        var window = new TerminalWindow(false, WorkspaceContext.Create(), services: Services);
        window.Show();
        window.Activate();
        return true;
    }
}
