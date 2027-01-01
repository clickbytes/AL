using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia;

namespace AL.Desktop;

internal sealed class TabBarBindings(TerminalWindow ui)
{
    internal readonly StackPanel sessionTabs = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    internal readonly AgentStateBrushes agentBrushes = new();
    private TabChrome TabStyle => field ??= new(ui.brushes, ui.AppearanceUi.theming, agentBrushes, TerminalWindow.ActionButton);

    internal ScreenRow screenRow => ScreenStrip.Row;
    private TabCpuMonitor Cpu => ui.parts.Terminals.Cpu;
    internal TabCpuSampler tabCpu => Cpu.Samples;
    internal void HearBells() => ui.parts.Terminals.Bells.Hear(ui.controller.Sessions, ui.settings.Current.Bell);

    internal void ConfigureAgentStates()
    {
        ui.Agents.WaitingAgents.ShowWaitingAgents();
        ui.controller.ProgramsReported = programs => ui.Services.AgentStates.Report(ui.controller, programs);
        ui.Opened += (_, _) =>
        {
            ui.parts.Terminals.AgentTabs.Start(ui.Agents.WaitingAgents.ShowWaitingAgents);
            ui.Services.Attention.Start();
        };
        ui.Activated += (_, _) => ui.Services.Attention.Evaluate();
        ui.Closed += (_, _) => ui.parts.Terminals.AgentTabs.Dispose();
    }

    internal (TabCpuTarget? Key, SessionController? Owner) ScreenCpuTarget(Guid? id, Guid? pane) =>
        TabCpuMonitor.Target(ui.paneState, id, pane);

    private TabMetering TabMetrics => field ??= new(Cpu, ui.Monitoring.ResourceTools.Focus, new(ui, id => ui.Monitoring.OpenResourcesAtAsync(id)),
        ui.Agents.AccountTitle, () => new(ui.IsActive, ui.IsVisible, ui.tools.IsVisible, ui.tools.Current == "Resources"),
        () => { ui.Monitoring.UpdateInspectorSummary(); ui.Monitoring.UpdateResourcesPage(); ui.Options.RefreshFooterMetrics(); }, ui.Seen);

    private ScreenTabMenus ScreenMenus => field ??= new(ui.Seen, ui.Seen, ui.LayoutUpdates, RenderScreenTabs,
        new(ui.ClosingScreens.CloseScreenAsync, id => ui.ClosingScreens.MoveToBackgroundAsync(id), id => ui.Explorer.RenameNodeAsync(id, null),
            id => ui.ScreenUi.MoveScreenAsync(id, null), ui.Reopening.ReopenClosedScreenAsync, () => ui.Reopening.ReopenBlocker is null));

    private ScreenTabLabels ScreenLabels => field ??= new(ui.Toolbar.tabs, ui.paneState, ui.screenNames, ui.Saving.snapshotMap,
        id => ui.PaneUi.restoredPaneBindings.GetValueOrDefault(id)?.ProfileId, ui.Services.Titles, ui.Services.AgentStates,
        ui.parts.Terminals.Bells, TabStyle);
    private ScreenTabStrip ScreenStrip => field ??= new(ui.Toolbar.strip, ui.Seen, ui.tools, TabStyle, Cpu, ScreenLabels, ScreenMenus);

    internal void BuildScreenRow()
    {
        ScreenStrip.Attach(ui.Seen, ui.InputUi.Shortcuts, ui.Toolbar.ShowNewTabOptions);
        ui.Opened += (_, _) => TabMetrics.Opened();
        ui.Closed += (_, _) => TabMetrics.Closed();
    }
    internal void RenderScreenTabs() => ScreenStrip.Render();
    internal void UpdateScreenTabLabels() => ScreenLabels.Update();
    internal ContextMenu ScreenTabMenu(Guid id) => ScreenMenus.Create(id);

    private SessionTabMenus SessionMenus => field ??= new(ui.SessionsUi.CatalogWindows, ScreenMenus, () => ui.InputUi.CanCreateWorkspace,
        target => ((WindowEndpoints)target).Window.TabBar.TabCommands, CloseSession);

    private SessionTabCommands TabCommands => field ??= new(() => ui.CatalogUi.RunCommandAsync(WorkspaceActionIds.NewSession),
        ui.Explorer.RenameSessionAsync, ui.SessionsUi.OpenSessionRecoveryAsync, ui.Monitoring.OpenBudgetsAsync, ui.SessionsUi.OpenSessionCatalogAsync);

    internal ContextMenu SessionTabMenu() => SessionMenus.Create(ui.Workspace.Id);
    internal ContextMenu SessionTabMenu(Guid id) => SessionMenus.Create(id);

    private SessionTabStrip SessionStrip => field ??= new(sessionTabs, ui.Toolbar.sessionScrolling, ui.Seen, TabStyle, Cpu,
        ui.parts.Terminals.AgentTabs, SessionMenus, member => ((WindowEndpoints)member).Window.IsVisible);

    private SessionTabRefresh TabUpdates => field ??= new(ui.Seen, (target, open) =>
    {
        var window = ((WindowEndpoints)target).Window;
        window.TabBar.SessionStrip.Render(open);
        window.Explorer.UpdateScreenOverview();
        window.Landing.RefreshHomeIfShown();
    });
    internal void PublishScreenCount() => TabUpdates.PublishCount(ui.IsVisible);
    internal void RenameOpenSession(Guid id, string name) => TabUpdates.Rename(id, name);
    internal void RefreshSessionTabs() => TabUpdates.Refresh();

    internal TerminalWindow[] OpenSessionWindows() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime
            ? lifetime.Windows.OfType<TerminalWindow>().Where(w => w.IsVisible && !w.closing).ToArray()
            : ui.closing ? [] : [ui];

    // Its terminals keep running, and the session can be opened again.
    internal void CloseSession(Guid id)
    {
        Window[] windows = Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime
            ? lifetime.Windows.Where(window => window is IWorkspaceWindow owned && owned.Workspace.Id == id).ToArray()
            : id == ui.Workspace.Id ? [ui] : [];
        foreach (var window in windows) window.Close();
    }
}
