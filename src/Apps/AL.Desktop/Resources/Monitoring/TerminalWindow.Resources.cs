namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private ResourcePresenter samples = null!;
    private SessionInspectorView inspectorView = null!;
    private ResourcesView resourcesPage = null!;

    private void ConfigureResources()
    {
        inspectorView = new(Surface, Text, Muted, Accent, ThemeBorder, ThemeSelected);
        resourcesPage = new(Surface, Text, Muted, Accent, ThemeBorder, ThemeSelected);
        resourcesPage.Manage += () => _ = OpenBudgetsAsync();
        samples = new ResourcePresenter(CurrentResourceSelection, state =>
        {
            inspectorView.Update(state);
            UpdateInspectorSummary();
            if (state.Busy || state.Session is null) inspectorView.ShowCpuPolicy("");
            else _ = ShowSelectedCpuPolicyAsync(state.Target);
        }, resourcesPage.Update);
        inspectorView.Reload += ReloadResources;
        resourcesPage.Reload += ReloadResources;
        inspectorView.OpenResources += () => _ = OpenBudgetsAsync();
        inspectorView.ApplyLimit += ApplySessionLimit;
        resourcesPage.ApplyLimit += ApplySessionLimit;
    }

    private void UpdateInspectorSummary()
    {
        if (!inspectorDock.IsVisible || closing) return;
        var windows = OpenSessionWindows().Where(window => window.Workspace.Id == Workspace.Id).Append(this).Distinct().ToArray();
        var screens = new HashSet<Guid>();
        var panesInSession = new HashSet<Guid>();
        var known = new HashSet<TabCpuTarget>();
        var referenced = new HashSet<Guid>();
        foreach (var window in windows)
        foreach (var screen in window.tabs.Views)
        {
            screens.Add(screen.ViewId);
            if (window.layouts.TryGetValue(screen.ViewId, out var layout))
            {
                foreach (var pane in layout.Panes)
                {
                    panesInSession.Add(pane.PaneId);
                    Include(window, pane.SessionId, pane.PaneId);
                }
            }
            else
            {
                panesInSession.Add(screen.ViewId);
                Include(window, screen.SessionId, null);
            }
        }

        void Include(TerminalWindow window, Guid? sessionId, Guid? pane)
        {
            if (sessionId is not Guid id || id == Guid.Empty) return;
            referenced.Add(id);
            if (window.ScreenCpuTarget(id, pane).Key is { } target) known.Add(target);
        }

        int terminalCount = known.Count + referenced.Except(known.Select(key => key.Session)).Count();
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        var samples = known.Select(target =>
        {
            var ordered = windows.Select(window => window.tabCpu.Latest(target, now))
                .OrderByDescending(sample => sample.Timestamp).ToArray();
            return (Cpu: ordered.FirstOrDefault(sample => sample.Cpu.HasValue).Cpu,
                Processes: ordered.FirstOrDefault(sample => sample.Processes.HasValue).Processes);
        }).ToArray();
        var cpu = samples.Where(sample => sample.Cpu.HasValue).ToArray();
        var processes = samples.Where(sample => sample.Processes.HasValue).ToArray();
        var processText = processes.Length > 0 ? processes.Sum(sample => sample.Processes!.Value).ToString() : "â€”";
        var cpuText = cpu.Length > 0 ? $"{cpu.Sum(sample => sample.Cpu!.Value.Usage) / 100:0.##}%" : "â€”";
        var selected = displayedTab is Guid screenId && ActiveViewId is Guid paneId
            ? $"{ScreenTitle(screenId, tabs.Views.ToList().FindIndex(s => s.ViewId == screenId))} Â· {PalettePaneLabel(screenId, paneId)}"
            : "";
        if (ActiveController.Current is { } current)
        {
            var reading = tabCpu.Latest(ScreenCpuTarget(current.Id, ActiveViewId).Key, now).Cpu;
            selected += reading is { } r ? $"  CPU now {r.Usage / 100:0.##}%" : "  CPU now â€”";
        }
        inspectorView.UpdateSummary($"{PaletteSessionLabel()}\nScreens {screens.Count} Â· Panes {panesInSession.Count} Â· Terminals {terminalCount}\n" +
            $"CPU now {cpuText} ({cpu.Length}/{terminalCount} reporting)\nLocal processes {processText} ({processes.Length}/{terminalCount} reporting)", selected);
    }

    private ResourceSelection CurrentResourceSelection()
    {
        if (closing) return default;
        var owner = ActiveController;
        var target = new ResourceTarget(owner.Generation, ActiveViewId, owner.Current?.Id ?? Guid.Empty,
            owner.Current?.Epoch ?? 0, owner.Current?.Exited == true, owner.ActiveWriter, navigation.Revision);
        return new(owner, target, inspectorDock.IsVisible, tools.Current == "Resources");
    }

    private void ReloadResources() => SyncResourceTarget(force: true);

    private void SyncResourceTarget(bool force = false) => _ = samples.SyncAsync(force);

    private void ApplySessionLimit(ResourceTarget target, int basisPoints)
    {
        if (!closing) _ = ApplyScopedLiveCpuAsync(target, basisPoints);
    }

    private Task<string> ShowResourcesAsync(Guid view)
    {
        if (view != ActiveViewId) return Task.FromResult("The selected session is unavailable.");
        SetInspector(true);
        return Task.FromResult("Resource inspector opened.");
    }
}
