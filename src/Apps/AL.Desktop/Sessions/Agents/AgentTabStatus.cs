namespace AL.Desktop;

/// <summary>Updates the headers and one badge per workspace after agent state changes.</summary>
internal sealed class AgentTabStatus(AgentStates states, IOpenWindows windows, IWindowLife life, IRedraw redraw)
    : IDisposable
{
    private readonly Dictionary<Guid, (AgentStateBadge Badge, TabCpuIndicator Meter, string Hint)> badges = [];
    private Action? showWaiting;

    internal void Start(Action refreshWaiting)
    {
        showWaiting = refreshWaiting;
        states.Changed -= Changed;
        states.Changed += Changed;
    }

    internal void Clear() => badges.Clear();

    internal void Add(Guid workspace, AgentStateBadge badge, TabCpuIndicator meter, string hint,
        IReadOnlyList<IOpenWindow> open)
    {
        badges.Add(workspace, (badge, meter, hint));
        Show(workspace, open);
    }

    private void Changed()
    {
        if (life.Ending) return;
        showWaiting?.Invoke();
        redraw.Window();
        redraw.ScreenTabs();
        foreach (var pane in windows.Own.Panes.Views.Values) pane.RefreshHeader();
        var open = windows.All;
        foreach (var id in badges.Keys) Show(id, open);
    }

    private void Show(Guid workspace, IReadOnlyList<IOpenWindow> open)
    {
        var (badge, meter, hint) = badges[workspace];
        var status = states.Urgent(open.SessionsOf(workspace));
        badge.Show(status);
        meter.Describe(status is null ? hint : $"{hint} · {status.Description}");
    }

    public void Dispose()
    {
        states.Changed -= Changed;
        showWaiting = null;
        Clear();
    }
}
