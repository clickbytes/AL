using Avalonia.Controls;

namespace AL.Desktop;

internal sealed class DockSessions(
    SessionController controller, IActivePane activePane, AgentAccounts accounts, INotices notices,
    Func<Dictionary<Guid, TerminalPlace>> placesNow, Func<Task> openCatalog,
    Action hideNarrowDock, Func<Guid, Task> showTerminal)
{
    private DockList<OverviewTarget> dockSessions = null!;

    internal DockList<OverviewTarget> Build(FilesPalette colors)
    {
        var all = WorkspaceButtonStyle.CreateOutline("All sessions…", colors.Text, colors.Border, "DockAllSessions");
        all.Click += (_, _) => _ = UiCommand.RunAsync(openCatalog, "Open sessions");
        return dockSessions = new DockList<OverviewTarget>("DockTerminalList", colors.Text, colors.Muted, all, async target =>
        {
            if (!controller.Sessions.Any(s => target.Matches(controller.Generation, s)))
            {
                notices.Refuse(CommandAvailability.Outdated);
                return;
            }
            hideNarrowDock();
            await showTerminal(target.Session.Id);
        });
    }

    internal void Refresh()
    {
        if (!controller.Connected) { dockSessions.Update("Session host disconnected.", []); return; }
        var active = activePane.Controller.Current?.Id;
        var places = placesNow();
        var rows = controller.Sessions.Where(s => !s.Exited).Select(session =>
        {
            var model = TerminalRowPresenter.Build(session, accounts.LabelFor(session.Id),
                places.GetValueOrDefault(session.Id), null, false, DateTimeOffset.UtcNow);
            var label = session.Id == active ? "Active · " + model.Title : model.Title;
            return new DockRow<OverviewTarget>(label, (model.Place ?? "In background") + $" · PID {session.ProcessId}",
                new(controller.Generation, session));
        }).ToArray();
        dockSessions.Update(rows.Length switch { 0 => "No running terminals.", 1 => "1 running terminal",
            _ => $"{rows.Length} running terminals" }, rows);
    }
}
