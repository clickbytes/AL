using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private ResourcePresenter samples = null!;
    private SessionInspectorView inspectorView = null!;
    private ResourcesView resourcesPage = null!;
    private Guid? resourceRow;

    private void ConfigureResources()
    {
        inspectorView = new(Surface, Text, Muted, Accent, ThemeBorder);
        resourcesPage = new(Surface, Text, Muted, Accent, ThemeBorder, ThemeSelected);
        resourcesPage.Manage += () => _ = OpenBudgetsAsync();
        resourcesPage.Reconnect += () => _ = UiCommand.RunAsync(ReconnectAsync, "Reconnect");
        resourcesPage.NewScreen += () => _ = UiCommand.RunAsync(() => NewTabAsync(), "New screen");
        samples = new ResourcePresenter(CurrentResourceSelection, state =>
        {
            if (paneResourcesContent is { } flyout)
            {
                var reading = tabCpu.Latest(ScreenCpuTarget(state.Target.Session, state.Target.View).Key,
                    System.Diagnostics.Stopwatch.GetTimestamp()).Cpu;
                flyout.Update(state, inspectedPane?.Context, cpuBasisPoints: reading is { } cpu ? (int)cpu.Usage : null);
            }
            if (!ResourcePolicyVisible) return;
            inspectorView.Update(state);
            UpdateInspectorSummary();
            if (state.Busy || state.Session is null) inspectorView.ShowCpuPolicy("");
            else _ = ShowSelectedCpuPolicyAsync(state.Target);
        }, resourcesPage.Update);
        inspectorView.Reload += ReloadResources;
        inspectorView.Unpin += () =>
        {
            resourcePinned = false;
            inspectedPane = null;
            SyncResourceTarget();
        };
        resourcesPage.Reload += ReloadResources;
        resourcesPage.RowSelected += id =>
        {
            resourceRow = id;
            UpdateResourcesPage();
            SyncResourceTarget();
        };
        resourcesPage.ShowRequested += id => _ = UiCommand.RunAsync(() =>
        {
            tools.ReturnToTerminal();
            return ShowTerminalAsync(id);
        }, "Show terminal");
        inspectorView.OpenResources += () => _ = UiCommand.RunAsync(OpenResourcesFromInspectorAsync, "Open Resources");
        inspectorView.ApplyLimit += ApplySessionLimit;
        resourcesPage.ApplyLimit += ApplySessionLimit;
    }

    private void ShowResourcesHost()
    {
        resourcesPage.ShowHost(controller.Connected, controller.Sessions.Count(session => !session.Exited));
        UpdateResourcesPage();
    }

    private Task OpenResourcesFromInspectorAsync() => OpenResourcesAtAsync(resourcePinned ? inspectedPane?.Session : null);

    /// <param name="terminal">The row to choose, or null to keep the choice of the page.</param>
    private async Task OpenResourcesAtAsync(Guid? terminal)
    {
        if (!await tools.OpenAsync("Resources") || terminal is null) return;
        resourceRow = terminal;
        UpdateResourcesPage();
        SyncResourceTarget();
    }

    private void UpdateResourcesPage()
    {
        if (closing || tools.Current != "Resources") return;
        var places = OpenTerminalPlaces();
        var now = DateTimeOffset.UtcNow;
        var rows = TerminalUsageSource.Rows(controller.Connected ? controller.Sessions : [], controller.Generation,
            tabCpu, System.Diagnostics.Stopwatch.GetTimestamp(), session =>
            {
                var model = TerminalRowPresenter.Build(session, AgentAccounts.Shared.LabelFor(session.Id),
                    places.GetValueOrDefault(session.Id), null, false, now);
                return (model.Title, model.Place ?? "In background");
            });
        if (resourceRow is { } chosen && rows.All(row => row.Session != chosen)) resourceRow = null;
        resourcesPage.ShowRows(rows, resourceRow);
    }

    // The pane or window connection that holds a terminal, when this window has one.
    private SessionController? ResourceHolder(Guid session) =>
        panes.Values.Select(view => view.Controller).Prepend(controller).FirstOrDefault(owner =>
            owner.Generation == controller.Generation && owner.Current?.Id == session);

    private void UpdateInspectorSummary()
    {
        if (closing) return;
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (paneResourcesContent is { } flyout && inspectedPane is { } inspected)
        {
            var key = new TabCpuTarget(inspected.Generation, inspected.Session, inspected.Started);
            flyout.History.Update(tabCpu.History(key), now);
            var latest = tabCpu.Latest(key, now);
            var sample = ResourceFreshness.IsCurrent(latest.Timestamp, now) ? latest.Cpu : null;
            flyout.UpdateCpu(sample is { } shown ? (int)shown.Usage : null);
        }
        if (!DetailsVisible) return;
        var historyTarget = resourcePinned && inspectedPane is { } pinnedHistory
            ? new TabCpuTarget(pinnedHistory.Generation, pinnedHistory.Session, pinnedHistory.Started)
            : ScreenCpuTarget(ActiveController.Current?.Id, ActiveViewId).Key;
        var history = tabCpu.History(historyTarget);
        inspectorView.History.IsVisible = history.Count > 0;
        inspectorView.History.Update(history, now);
        inspectorView.ShowReadings(tabCpu.Newest(historyTarget, now));
        var windows = OpenSessionWindows().Where(window => window.Workspace.Id == Workspace.Id).Append(this).Distinct().ToArray();
        var screens = new HashSet<Guid>();
        var known = new HashSet<TabCpuTarget>();
        var referenced = new HashSet<Guid>();
        foreach (var window in windows)
        foreach (var screen in window.tabs.Views)
        {
            screens.Add(screen.ViewId);
            if (window.layouts.TryGetValue(screen.ViewId, out var layout))
            {
                foreach (var pane in layout.Panes)
                    Include(window, pane.SessionId, pane.PaneId);
            }
            else Include(window, screen.SessionId, null);
        }

        void Include(TerminalWindow window, Guid? sessionId, Guid? pane)
        {
            if (sessionId is not Guid id || id == Guid.Empty) return;
            referenced.Add(id);
            if (window.ScreenCpuTarget(id, pane).Key is { } target) known.Add(target);
        }

        int terminalCount = known.Count + referenced.Except(known.Select(key => key.Session)).Count();
        var samples = known.Select(target =>
        {
            var ordered = windows.Select(window => window.tabCpu.Latest(target, now))
                .OrderByDescending(sample => sample.Timestamp).ToArray();
            return (Cpu: ordered.FirstOrDefault(sample => sample.Cpu.HasValue).Cpu,
                Processes: ordered.FirstOrDefault(sample => sample.Processes.HasValue).Processes);
        }).ToArray();
        var cpu = samples.Where(sample => sample.Cpu.HasValue).ToArray();
        var processes = samples.Where(sample => sample.Processes.HasValue).ToArray();
        var use = new List<string>();
        if (cpu.Length > 0)
            use.Add($"CPU {ResourceFormatting.Share(cpu.Sum(sample => sample.Cpu!.Value.Usage))}");
        if (processes.Length > 0) use.Add($"{processes.Sum(sample => sample.Processes!.Value)} processes");
        var measured = Math.Min(cpu.Length, processes.Length);
        var usage = use.Count == 0 ? "" : "\n" + string.Join(" · ", use) +
            (measured < terminalCount ? $" ({measured} of {terminalCount} measured)" : "");
        var selected = displayedTab is Guid screenId && ActiveViewId is Guid paneId
            ? $"{PalettePaneLabel(screenId, paneId)}\n{PaletteSessionLabel()}, " +
                ScreenTitle(screenId, tabs.Views.ToList().FindIndex(s => s.ViewId == screenId))
            : "";
        inspectorView.SetPinned(resourcePinned);
        if (resourcePinned) selected = inspectedPane?.Context ?? "";
        inspectorView.UpdateSummary($"{PaletteSessionLabel()}\n{screens.Count} {(screens.Count == 1 ? "screen" : "screens")} · " +
            $"{terminalCount} {(terminalCount == 1 ? "terminal" : "terminals")}{usage}", selected);
    }

    private ResourceSelection CurrentResourceSelection()
    {
        if (closing) return default;
        if (tools.Current == "Resources")
        {
            var chosen = resourceRow ?? Guid.Empty;
            var holder = ResourceHolder(chosen);
            var source = holder ?? controller;
            return new(source, new(source.Generation, null, chosen, holder?.Current?.Epoch ?? 0, false,
                holder?.ActiveWriter, navigation.Revision), false, true);
        }
        if (inspectedPane is { } pinned && (paneResourcesContent is not null || resourcePinned && DetailsVisible))
        {
            var inspected = ResolveResourceOwner(pinned.Pane);
            if (inspected?.Generation == pinned.Generation && inspected.Current is { } current && current.Id == pinned.Session && current.StartedUtcTicks == pinned.Started)
            {
                var selected = current;
                return new(inspected, new(pinned.Generation, pinned.Pane, pinned.Session, selected.Epoch,
                    selected.Exited, inspected.ActiveWriter, navigation.Revision), true, false);
            }
            return new(controller, new(pinned.Generation, pinned.Pane, pinned.Session, 0, true, null,
                navigation.Revision), true, false);
        }
        var owner = ActiveController;
        var target = new ResourceTarget(owner.Generation, ActiveViewId, owner.Current?.Id ?? Guid.Empty,
            owner.Current?.Epoch ?? 0, owner.Current?.Exited == true, owner.ActiveWriter, navigation.Revision);
        return new(owner, target, DetailsVisible, false);
    }

    private void ReloadResources() => SyncResourceTarget(force: true);

    private void SyncResourceTarget(bool force = false) => _ = samples.SyncAsync(force);

    private void ApplySessionLimit(ResourceTarget target, TerminalJobLimits limits)
    {
        if (!closing) _ = ApplyScopedLimitsAsync(target, limits);
    }

    private Task<string> ShowResourcesAsync(Guid view)
    {
        if (view != ActiveViewId) return Task.FromResult("The selected session is unavailable.");
        paneResourcesPopup?.Hide();
        resourcePinned = false;
        inspectedPane = null;
        SetInspector(true);
        return Task.FromResult("Resource inspector opened.");
    }
}
