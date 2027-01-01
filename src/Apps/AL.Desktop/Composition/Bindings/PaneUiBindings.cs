using AL.Workspaces;
using Avalonia.Controls;
using Avalonia;

namespace AL.Desktop;

internal sealed class PaneUiBindings(TerminalWindow ui)
{
    internal const string NoRoomToSplit = "Open a screen with room for another pane before splitting.";
    internal Dictionary<Guid, WorkspaceLayout> layouts => ui.paneState.Layouts;
    internal Dictionary<Guid, Pane> panes => ui.paneState.Views;
    internal readonly PaneIdentities identities = new();
    internal Dictionary<Guid, string> paneNames => identities.Names;
    internal Dictionary<Guid, WorkspacePaneSnapshot> restoredPaneBindings => identities.Saved;
    internal Dictionary<Guid, ConnectionProfile> sshProfiles => identities.Connections;
    private PaneInputController paneInput = null!;
    internal Guid? displayedTab => ui.paneState.DisplayedScreen;
    internal readonly PaneZoomState paneZoom = new();
    internal WorkspaceLayout? ActiveLayout => ui.paneState.ActiveLayout;
    internal Pane? ActivePane => ui.paneState.ActivePane;

    // Without an active pane, as on Home, the link and a terminal that is never shown answer, so nothing can be typed.
    internal SessionController ActiveController => ui.paneState.ResolveController(ui.controller);
    internal TerminalView ActiveTerminal => ui.paneState.ResolveTerminal(noTerminal);
    internal readonly TerminalView noTerminal = new();

    // What the window shows while it has no screen.
    internal readonly Border emptySurface = new() { BorderThickness = new Thickness(1) };

    internal SessionController NewPaneController()
    {
        var created = new SessionController();
        ui.PaneConnecting?.Invoke(created);
        return created;
    }

    internal Pane PreparePane(WorkspacePane leaf, Guid generation)
    {
        var view = new Pane(leaf, ActivateWorkspacePane, ui.AppearanceUi.committedTheme, ui.InputScopes, PaneAgents.Of(ui.Services))
            { ExpectedGeneration = generation };
        ui.PaneConnecting?.Invoke(view.Controller);
        return view;
    }

    internal Control BuildPaneSurface()
    {
        paneInput = new PaneInputController(ui, ui.paneState, id => Headers.ResolveHeader(id), FocusPane, ui.ScreenUi.ShowPaneLayout);
        emptySurface.BorderBrush = ui.AppearanceUi.ThemeBorder;
        return emptySurface;
    }

    internal IReadOnlyDictionary<Guid, string> DisplayedPaneNames(WorkspaceLayout layout) =>
        PaneDisplayNames.For(layout, panes, paneNames, ui.Services.Accounts.LabelFor);

    private PaneSelection PaneChoices => field ??= new(ui.paneState, ui.screens, paneZoom, ui.ScreenUi.ScreenDisplay, ui.navigation,
        ui.Seen, ui.LayoutUpdates, ui.Seen, ui.Seen, () => ui.search.Dismiss(false));

    internal PaneLifecycle PaneRemoval => field ??= new(ui.paneState, identities, ui.Toolbar.tabs, ui.ClosingScreens.panesClosing, ui.navigation, ui.Seen,
        ui.LayoutUpdates, ui.Seen, ui.Seen, ui.Navigate, ui.ScreenUi.ScreenDisplay, ui.ScreenUi.Origins, RefreshActivePane, () => ui.search.Dismiss(false),
        () => ui.ClosingScreens.sessionEmptied = true);

    private PaneSplits Splits => field ??= new(ui.paneState, ui.navigation, ui.controller, ui.Phases, ui.Seen, ui.Navigate,
        ui.Programs.launchDefaults, () => ui.Programs.Shells, ui.statusBar.Activity, ui.Dialogs, ui.Notices, () => ui.Accent,
        new(NewPaneController, PreparePane, ConfigurePaneMenu, ui.ReportFromTerminal, RefreshActivePane, ui.Explorer.ShowPaneEnd),
        ui.ScreenUi.ScreenDisplay);

    private PaneHeaders Headers => field ??= new(ui.paneState, ui.Phases, ui.controller, ui.Navigate, paneInput, ui.Seen,
        ui.Programs.launchDefaults, ui.Programs.ShellChoiceName, SplitWorkspaceAsync, FillAgentSplits,
        (id, anchor) => ui.Monitoring.ShowPaneResources(id, anchor, ui.settings.Current.ResourceHeader == ResourceHeaderMode.Off
            ? ResourceHistoryMetric.Cpu : ResourceHistoryMetric.Both));

    private PaneEvents PaneBindings => field ??= new(ui.paneState, ui.settings, () => ui.InputUi.bindings, Headers,
        view => CreatePaneMenu(new ShownPane(HandleActions, view)), () => ui.AppearanceUi.currentAppearance?.TerminalFamily,
        (id, action) => { if (!ui.BlocksTerminalInput) ui.InputUi.ApplyPaneTextSizeAction(id, action); },
        ui.ReportFromTerminal, ui.Agents.RefreshHistoryStates, ui.Explorer.ShowPaneEnd);

    private PaneWindowMove PaneMove => field ??= new(ui.Seen, identities, ui.navigation, ui.Notices, ui.LayoutUpdates,
        PaneRemoval, ui.Saving.TryCloseScreenTabAsync, CreatePaneDestination, RememberMovedLayout);

    private PaneDestinationWindow CreatePaneDestination()
    {
        var target = new TerminalWindow(diagnostic: true, workspace: ui.Workspace, services: ui.Services)
            { WindowState = WindowState.Maximized, PaneConnecting = ui.PaneConnecting };
        ui.PaneConnecting?.Invoke(target.controller);
        return new(target.Seen, target.Context.Opener, target.PaneUi.identities, target.LayoutUpdates);
    }

    private PaneHandleActions HandleActions => field ??= new(view => Headers.ActivatePane(view.Header, () => view.PaneId),
        view => PaneMove.MovePaneToNewWindowAsync(view), (id, screen) => ui.ScreenUi.Placement.MovePaneToScreenAsync(id, screen),
        ui.ClosingScreens.CloseActivePaneAsync, ui.ClosingScreens.MoveActivePaneToBackgroundAsync, ui.ClosingScreens.EndActiveTerminalAsync);

    internal IPaneHandle? ActivePaneHandle() => ActivePane is { } view ? new ShownPane(HandleActions, view) : null;

    private void OpenPaneSearch()
    {
        if (ui.palette.IsVisible) ui.palette.Dismiss();
        if (ui.alcPanel.IsVisible) ui.alcPanel.Dismiss();
        _ = UiCommand.RunAsync(() => ui.CatalogUi.RunCommandAsync(WorkspaceActionIds.Find), "Find in terminal");
    }

    private PaneMenu CreatePaneMenu(IPaneHandle pane) => new(pane, new PaneMenuCommands
    {
        PaneCount = id => layouts.Values.FirstOrDefault(layout => layout.Panes.Any(leaf => leaf.PaneId == id))
            ?.Panes.Count ?? 1,
        HostReady = () => ui.controller.Connected,
        Find = OpenPaneSearch,
        Locations = location => ui.AppearanceUi.CommandsForLocation(pane, location),
        Context = hit => ui.FileTools.MenuContext(pane, hit),
        ContextKey = () => ActiveTerminal == pane.Terminal && !ui.BlocksTerminalInput
            ? ui.FileTools.ShowContextAsync(pane.Terminal) : Task.CompletedTask,
        Split = SplitWorkspaceAsync,
        FillAgents = (items, axis, select) => FillAgentSplits(items, axis, select),
        SshProfiles = () => ui.Programs.connectionProfiles.Where(item => item.Protocol == ConnectionProtocol.Ssh).ToArray(),
        ConnectSsh = (profile, axis) => ActiveLayout is { } layout
            ? ui.Programs.ConnectProfileAsync(profile, axis, displayedTab, layout.ActivePaneId) : Task.CompletedTask,
        IsZoomed = id => displayedTab is Guid screen && paneZoom.IsZoomed(screen, id),
        Zoom = () => ActiveLayout is { } layout
            ? TogglePaneZoomAsync(layout, layout.ActivePaneId) : Task.CompletedTask,
        OtherScreens = ui.ScreenUi.OtherScreens,
        ShowCopy = ShowReadOnlyCopyAsync,
        Rename = () => displayedTab is Guid screen && ActiveLayout is { } layout
            ? ui.Explorer.RenameNodeAsync(screen, layout.ActivePaneId) : Task.CompletedTask,
        Shortcut = action => ui.InputUi.bindings.Gesture(action)
    });

    private Task ShowReadOnlyCopyAsync() =>
        displayedTab is Guid screen && ActiveLayout is { } layout && ActiveController.Current is { Exited: false } live
            ? ui.ScreenUi.Observers.ObserveTerminalAsync(screen, layout.ActivePaneId, live.Id, ui.controller.Generation) : Task.CompletedTask;

    private void FillAgentSplits(ItemCollection items, WorkspaceAxis axis, Func<bool> select) =>
        ui.Agents.BuildAccountMenu(axis, select).Fill(items);

    // The moved pane has a new ID in its new window. An older known state would bring the terminal back here too.
    internal void RememberMovedLayout()
    {
        if (((IWorkspaceWindow)ui).CanCapture) KnownWindowStates.Capture(ui);
    }
    internal void ConfigurePaneMenu(WorkspacePane pane, Pane view) => PaneBindings.ConfigurePaneMenu(pane, view);
    internal void RefreshPaneNames() => ui.ScreenUi.ScreenDisplay.RefreshPaneNames();
    internal void ActivateWorkspacePane(Guid id) => PaneChoices.ActivateWorkspacePane(id);
    internal void FocusPane(Guid id) => PaneChoices.FocusPane(id);
    internal bool CancelPaneDrag() => paneInput.CancelDrag();
    internal WorkspaceNode? VisiblePaneTree => PaneChoices.VisiblePaneTree;

    internal Task FocusVisiblePaneAsync(WorkspaceNode? captured, Guid destination) =>
        PaneChoices.FocusVisiblePaneAsync(captured, destination);

    internal Task ResizePaneAsync(WorkspaceLayout captured, Guid paneId, PaneDirection direction) =>
        PaneChoices.ResizePaneAsync(captured, paneId, direction);

    internal Task EqualizePaneSplitsAsync(WorkspaceLayout captured, Guid paneId) =>
        PaneChoices.EqualizePaneSplitsAsync(captured, paneId);

    internal Task TogglePaneZoomAsync(WorkspaceLayout captured, Guid paneId) =>
        PaneChoices.TogglePaneZoomAsync(captured, paneId);
    internal void SwapWithNext(Guid id) => PaneChoices.SwapWithNext(id);
    internal PaneSplitTarget? CaptureSplit(WorkspaceAxis axis) => Splits.CaptureSplit(axis);
    internal Task SplitWorkspaceAsync(WorkspaceAxis axis) => Splits.SplitWorkspaceAsync(axis);

    internal Task<Pane?> SplitAsync(PaneSplitTarget target, PaneStart start, Action<string> say,
        Action<Pane>? installed = null) => Splits.SplitAsync(target, start, say, installed);
    internal void Refuse(string message) => ui.Notify(message, NoticeSeverity.Warning);
    internal Task<bool> RemovePaneAsync(Guid id, Guid? source = null) => PaneRemoval.RemovePaneAsync(id, source);
    internal Task DisposeTabPanesAsync(Guid tab) => PaneRemoval.DisposeTabPanesAsync(tab);

    internal void ScheduleExitedPane(Guid screen, Guid pane, bool wasDisplayed) =>
        PaneRemoval.ScheduleExitedPane(screen, pane, wasDisplayed);

    internal void RefreshActivePane()
    {
        if (!ui.closing) ui.Refresh();
    }
}
