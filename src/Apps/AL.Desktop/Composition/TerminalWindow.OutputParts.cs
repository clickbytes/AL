namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private OutputInspector OutputInspector => field ??= new(Seen, paneState, Notices, Dialogs, statusBar.Activity,
        tools, PalettePaneLabel, RemoteLocationBlocker, location => UsePathAsync(location, OpenLocationAsync));
    private WatchNavigation WatchNavigation => field ??= new(Seen, controller, paneState, Seen, Navigate, Notices,
        id => restoredPaneBindings.GetValueOrDefault(id)?.Session, GoToSessionAsync, id => SelectAsync(id));
    private TerminalWatchController OutputWatch => field ??= BindOutputWatch();
    private WatchedTerminal? watched => OutputWatch.Current;

    private TerminalWatchController BindOutputWatch()
    {
        var watch = new TerminalWatchController(Seen, paneState, Seen, Dialogs, Notices, tools, Services.AgentStates,
            NewPaneController, RefreshDockWatch, GoToWatchedAsync);
        Closed += (_, _) => watch.Dispose();
        return watch;
    }

    private Task CompareOutputAsync() => OutputInspector.CompareOutputAsync();
    private Task ShowDiagnosticsAsync() => OutputInspector.ShowDiagnosticsAsync();
    private Task WatchTerminalAsync() => OutputWatch.WatchTerminalAsync();
    private void StopWatch(WatchedTerminal? watch) => OutputWatch.StopWatch(watch);
    private Task GoToWatchedAsync(WatchedTerminal watch) => WatchNavigation.GoToWatchedAsync(watch);
}
