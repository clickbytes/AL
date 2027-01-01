using Avalonia;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private DockList<OverviewTarget> dockSessions = null!;
    private TextBlock dockWatchText = null!;
    private Button dockPortStop = null!;
    private Button dockWatchStart = null!, dockWatchStop = null!, dockWatchGo = null!;

    private DockList<OverviewTarget> BuildDockSessions()
    {
        var all = WorkspaceButtonStyle.CreateOutline("All sessions…", Text, ThemeBorder, "DockAllSessions");
        all.Click += (_, _) => _ = UiCommand.RunAsync(OpenSessionCatalogAsync, "Open sessions");
        return dockSessions = new DockList<OverviewTarget>("DockTerminalList", Text, Muted, all, async target =>
        {
            if (!controller.Sessions.Any(s => target.Matches(controller.Generation, s)))
            {
                Refuse(CommandAvailability.Outdated);
                return;
            }
            if (narrow) SetInspector(false);
            await ShowTerminalAsync(target.Session.Id);
        });
    }

    private void RefreshDockSessions()
    {
        if (!controller.Connected) { dockSessions.Update("Session host disconnected.", []); return; }
        var active = ActiveController.Current?.Id;
        var places = OpenTerminalPlaces();
        var rows = controller.Sessions.Where(s => !s.Exited).Select(session =>
        {
            var model = TerminalRowPresenter.Build(session, AgentAccounts.Shared.LabelFor(session.Id),
                places.GetValueOrDefault(session.Id), null, false, DateTimeOffset.UtcNow);
            var label = session.Id == active ? "Active · " + model.Title : model.Title;
            return new DockRow<OverviewTarget>(label, (model.Place ?? "In background") + $" · PID {session.ProcessId}",
                new(controller.Generation, session));
        }).ToArray();
        dockSessions.Update(rows.Length switch { 0 => "No running terminals.", 1 => "1 running terminal",
            _ => $"{rows.Length} running terminals" }, rows);
    }

    private Control BuildDockWatch()
    {
        dockWatchText = WorkspaceStyle.Label("", Text);
        dockWatchText.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        dockWatchText.Name = "DockWatchStatus";
        dockWatchStart = WorkspaceButtonStyle.CreateOutline("Watch this terminal…", Text, ThemeBorder, "DockWatchStart");
        dockWatchStop = WorkspaceButtonStyle.CreateOutline("Stop watch", Text, ThemeBorder, "DockWatchStop");
        dockWatchGo = WorkspaceButtonStyle.CreateOutline("Go to terminal", Text, ThemeBorder, "DockWatchGo");
        dockPortStop = WorkspaceButtonStyle.CreateOutline("Stop port watch", Text, ThemeBorder, "DockPortStop");
        dockPortStop.IsVisible = false;
        dockPortStop.Click += (_, _) =>
        {
            listenerWatch?.Cancel();
            RefreshDockWatch();
        };
        dockWatchStart.Click += (_, _) => _ = UiCommand.RunAsync(async () =>
        {
            await WatchTerminalAsync();
            RefreshDockWatch();
        }, "Watch terminal");
        dockWatchGo.Click += (_, _) =>
        {
            if (watched is not { } target) return;
            if (narrow) SetInspector(false);
            _ = UiCommand.RunAsync(() => GoToWatchedAsync(target), "Go to watched terminal");
        };
        dockWatchStop.Click += (_, _) => { StopWatch(watched); RefreshDockWatch(); };
        return new StackPanel
        {
            Margin = new Thickness(9, 10), Spacing = 8,
            Children = { dockWatchText, dockWatchGo, dockWatchStop, dockWatchStart, dockPortStop }
        };
    }

    private void RefreshDockWatch()
    {
        var port = listenerWatch is { IsCancellationRequested: false };
        dockPortStop.IsVisible = port;
        if (port) dockPortStop.Content = $"Stop watching TCP {watchedPort}";
        dockWatchText.Text = watched is { } watch ? $"Watching {watch.Label}\n{watch.Condition}" :
            port ? $"Watching TCP {watchedPort} for changes." :
            "No active watch. Get a notification when a command finishes, output changes or an agent needs input.";
        dockWatchGo.IsVisible = dockWatchStop.IsVisible = watched is not null;
        dockWatchStart.Content = watched is null ? "Watch this terminal…" : "Change watch…";
        dockWatchStart.IsEnabled = ActiveController.Current is { Exited: false } && ActiveController.Frame is not null;
    }
}
