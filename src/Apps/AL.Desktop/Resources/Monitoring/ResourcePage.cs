using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>The Resources page and its current row, including terminals with no visible pane.</summary>
internal sealed class ResourcePage(WorkspaceToolHost tools, SessionController controller, IActivePane active,
    IWindowLife life, AgentAccounts accounts, TabCpuSampler tabCpu, ResourceFocus focus, ResourcesView view,
    Func<Dictionary<Guid, TerminalPlace>> placesBySession)
{
    internal bool Visible => tools.Current == "Resources";

    internal void Bind(Action reload, Action sync, Func<Task> manage, Func<Task> reconnect, Func<Task> newScreen,
        Func<Guid, Task> show, Action<ResourceTarget, TerminalJobLimits> apply)
    {
        view.Manage += () => _ = manage();
        view.Reconnect += () => _ = UiCommand.RunAsync(reconnect, "Reconnect");
        view.NewScreen += () => _ = UiCommand.RunAsync(newScreen, "New screen");
        view.Reload += reload;
        view.RowSelected += Choose;
        view.ShowRequested += id => _ = UiCommand.RunAsync(() =>
        {
            tools.ReturnToTerminal();
            return show(id);
        }, "Show terminal");
        view.ApplyLimit += apply;
        this.sync = sync;
    }

    private Action sync = null!;

    internal void Register() => tools.Register("Resources", view, () =>
    {
        focus.Row = active.Controller.Current?.Id;
        ShowHost();
        sync();
        return Task.CompletedTask;
    });

    internal void ShowHost()
    {
        view.ShowHost(controller.Connected, controller.Sessions.Count(session => !session.Exited));
        Update();
    }

    internal async Task OpenAsync(Guid? terminal)
    {
        if (await tools.OpenAsync("Resources") && terminal is { } id) Choose(id);
    }

    private void Choose(Guid? id)
    {
        focus.Row = id;
        Update();
        sync();
    }

    internal void Update()
    {
        if (life.Ending || !Visible) return;
        var places = placesBySession();
        var now = DateTimeOffset.UtcNow;
        var rows = TerminalUsageSource.Rows(controller.Connected ? controller.Sessions : [], controller.Generation,
            tabCpu, System.Diagnostics.Stopwatch.GetTimestamp(), session =>
            {
                var model = TerminalRowPresenter.Build(session, accounts.LabelFor(session.Id),
                    places.GetValueOrDefault(session.Id), null, false, now);
                return (model.Title, model.Place ?? "In background");
            });
        if (focus.Row is { } chosen && rows.All(row => row.Session != chosen)) focus.Row = null;
        view.ShowRows(rows, focus.Row);
    }
}
