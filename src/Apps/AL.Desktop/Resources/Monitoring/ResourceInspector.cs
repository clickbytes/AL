using System.Diagnostics;

namespace AL.Desktop;

/// <summary>Combines the current inspector selection with the CPU history of the same terminal.</summary>
internal sealed class ResourceInspector(IOpenWindows windows, IActivePane active, IWindowLife life, ResourceFocus focus,
    TabCpuSampler tabCpu, SessionInspectorView view, Func<bool> details, Func<Guid, Guid, string> paneLabel,
    ScreenNames names)
{
    private IPanes Panes => windows.Own.Panes;
    private string SessionLabel => windows.Own.Workspace.DisplayName ?? "Session";

    private string ScreenTitle(Guid id) =>
        names.Title(id, windows.Own.Screens.Views.ToList().FindIndex(s => s.ViewId == id));

    internal string? Context(Guid pane) => Panes.DisplayedScreen is Guid screen
        ? $"{ScreenTitle(screen)} · {paneLabel(screen, pane)}" : null;

    internal void Update(ResourceViewState state, PaneResourcesFlyout? flyout)
    {
        if (flyout is not null)
        {
            var reading = tabCpu.Latest(TabCpuMonitor.Target(Panes, state.Target.Session, state.Target.View).Key,
                Stopwatch.GetTimestamp()).Cpu;
            flyout.Update(state, focus.Inspected?.Context, cpuBasisPoints: reading is { } cpu ? (int)cpu.Usage : null);
        }
        view.Update(state);
        Summary(flyout);
    }

    internal void Summary(PaneResourcesFlyout? flyout)
    {
        if (life.Ending) return;
        var now = Stopwatch.GetTimestamp();
        if (flyout is not null && focus.Inspected is { } inspected)
        {
            var key = new TabCpuTarget(inspected.Generation, inspected.Session, inspected.Started);
            flyout.History.Update(tabCpu.History(key), now);
            var latest = tabCpu.Latest(key, now);
            var sample = ResourceFreshness.IsCurrent(latest.Timestamp, now) ? latest.Cpu : null;
            flyout.UpdateCpu(sample is { } shown ? (int)shown.Usage : null);
        }
        if (!details()) return;
        var historyTarget = focus.Pinned && focus.Inspected is { } pinnedHistory
            ? new TabCpuTarget(pinnedHistory.Generation, pinnedHistory.Session, pinnedHistory.Started)
            : TabCpuMonitor.Target(Panes, active.Controller.Current?.Id, Panes.ActiveLayout?.ActivePaneId).Key;
        var history = tabCpu.History(historyTarget);
        view.History.IsVisible = history.Count > 0;
        view.History.Update(history, now);
        view.ShowReadings(tabCpu.Newest(historyTarget, now));
        var selected = Panes.DisplayedScreen is Guid screen && Panes.ActiveLayout?.ActivePaneId is Guid pane
            ? $"{paneLabel(screen, pane)}\n{SessionLabel}, {ScreenTitle(screen)}"
            : "";
        view.SetPinned(focus.Pinned);
        if (focus.Pinned) selected = focus.Inspected?.Context ?? "";
        view.UpdateSummary(WorkspaceUsage.Summary(windows, SessionLabel, now), selected);
    }
}
