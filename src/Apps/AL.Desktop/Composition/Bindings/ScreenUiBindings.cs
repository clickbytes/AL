using AL.Session.Contracts;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia;

namespace AL.Desktop;

internal sealed class ScreenUiBindings(TerminalWindow ui)
{
    private (int Columns, int Rows) StartingGrid => ui.PaneUi.ActivePane is { } shown ? PaneStart.GridOf(shown.Terminal)
        : PaneStart.GridOfOnlyPane(ui.workspaceSurface.Bounds.Size, ui.PaneUi.noTerminal, ui.settings);

    internal IScreenOpener CreateScreenOpener()
    {
        var surface = new ScreenOpeningWindow(ui.PaneUi.NewPaneController, ui.PaneUi.PreparePane, ui.PaneUi.ConfigurePaneMenu, ui.ReportFromTerminal,
            ui.PaneUi.Refuse, () => ui.closing, ui.Toolbar.RefreshScreenLaunchFeedback, ShowOpenedScreen, FocusOpenedScreen, ui.Explorer.ShowPaneEnd);
        return new ScreenOpener(ui.controller, ui.Phases, ui.Programs.launchDefaults, () => ui.Programs.Shells, () => ui.InputUi.LaunchBlocker,
            () => StartingGrid, ui.tools.ReturnToTerminal, surface.Refuse, new(surface, ui.Phases, ui.controller, ui.paneState, ui.Toolbar.tabs));
    }

    internal Task<SessionInfo?> NewScreenAsync(string? shell, string? folder) =>
        ui.Context.Opener.OpenShellAsync(shell, folder);

    private Task<SessionInfo?> OpenScreenAsync(PaneStart start, Action<Pane>? installed = null,
        Action<string>? notStarted = null) => ui.Context.Opener.OpenAsync(start, installed, notStarted);

    internal void ShowOpenedScreen(Guid screen, Pane pane)
    {
        pane.StateChanged += ui.PaneUi.RefreshActivePane;
        ui.Saving.TrySelectScreen(screen);
    }

    private void FocusOpenedScreen(Guid screen)
    {
        if (!ui.closing && ui.PaneUi.displayedTab == screen && !ui.alcPanel.IsVisible && !ui.tools.IsVisible) ui.PaneUi.ActiveTerminal.Focus();
    }
    internal readonly Dictionary<Guid, WorkspaceLayoutView> screenViews = [];

    internal ScreenSurface ScreenDisplay => field ??= new(ui.screens, screenViews, ui.paneState, ui.PaneUi.paneZoom, ui.workspaceSurface,
        ui.PaneUi.emptySurface, ui.Toolbar.tabs, ui.LayoutUpdates, () => ui.PaneUi.CancelPaneDrag(), ui.PaneUi.DisplayedPaneNames);

    private LocalTerminalSelection ScreenChoices => field ??= new(ui.controller, ui.Navigate, ui.navigation, ui.Toolbar.tabs, ui.paneState,
        ui.Context.Opener, ui.Saving.TrySelectScreen);
    internal ScreenOrigins Origins => field ??= new(ui.Saving.snapshotMap, ui.screenNames, ui.Toolbar.tabs, ui.screens);

    internal PanePlacement Placement => field ??= new(ui.paneState, ui.navigation, ui.Toolbar.tabs, ui.Phases, ui.controller, ui.screenNames,
        Origins, screenViews, ui.Navigate, ui.Seen, ui.Seen, ui.LayoutUpdates, ui.Notices, () => ui.search.Dismiss(false), ui.PaneUi.RememberMovedLayout);

    internal PaneObserver Observers => field ??= new(ui.paneState, ui.Phases, ui.controller, ui.Notices, ui.Navigate, ScreenDisplay,
        (leaf, generation) => new Pane(leaf, ui.PaneUi.ActivateWorkspacePane, ui.AppearanceUi.committedTheme, ui.InputScopes, PaneAgents.Of(ui.Services))
            { ExpectedGeneration = generation }, ui.PaneUi.RefreshActivePane, ui.PaneUi.ConfigurePaneMenu);

    private ScreenArrangement ScreenLayoutCommands => field ??= new(ui.paneState, ui.screens, ui.Toolbar.tabs, ui.controller, ui.Phases,
        ui.navigation, ui.screenNames, ui.Services.Titles, ui.Notices, ui.LayoutUpdates, ui.Seen, ui.Navigate, ui.Seen, ScreenDisplay, Observers,
        ScreenTransfers.ScreenMoveCommands);

    private ScreenTransfer ScreenTransfers => field ??= new(ui.Seen, Origins, ui.PaneUi.identities, ui.screens, ui.navigation, ui.PaneUi.PaneRemoval,
        ui.statusBar.Activity, ui.Notices, ui.LayoutUpdates, ui.Seen, ui.Saving.CaptureMainWindow, snapshot => TerminalWindow.GetResumePlansAsync(snapshot),
        TerminalWindow.IsMainSnapshotFailure, () => ui.AppearanceUi.themeSelection.Own, ScreenDestinations,
        () => new TerminalWindow(true, ui.Workspace, services: ui.Services).ScreenUi.Receiver);

    private ScreenReceiver Receiver => field ??= new(ui.Seen, () => ui.IsVisible, Origins, ui.PaneUi.identities, ui.statusBar.Activity,
        ui.Notices, ui.LayoutUpdates, ui.Seen, ui.Seen, ui.AppearanceUi.CommitTheme, (tab, plans) => ui.Saving.CreateRestoredScreenAsync(tab, plans, preserveIds: true),
        staged => ui.Saving.AttachRestoredScreenAsync(staged), ui.Saving.CheckScreenInstallation, ui.Saving.InstallRestoredScreen, ui.Saving.TrySelectScreen);

    private static IEnumerable<ScreenReceiver> ScreenDestinations()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime lifetime) yield break;
        foreach (var window in lifetime.Windows.OfType<TerminalWindow>()) yield return window.ScreenUi.Receiver;
    }
    internal void ClearScreens() => ScreenDisplay.ClearScreens();
    internal void DisplayTabLayout(WorkspaceTab? tab) => ScreenDisplay.DisplayTabLayout(tab);
    internal void ShowPaneLayout(WorkspaceLayout layout) => ScreenDisplay.ShowPaneLayout(layout);
    internal IReadOnlyList<PaneScreenChoice> OtherScreens(Guid paneId) => Placement.OtherScreens(paneId);
    internal IEnumerable<WorkspaceCommand> ScreenCommands() => ScreenLayoutCommands.ScreenCommands();

    internal Task MoveScreenAsync(Guid active, TerminalWindow? destination) =>
        ScreenTransfers.MoveScreenAsync(active, destination?.ScreenUi.Receiver);

    /// <summary>False when no screen was opened.</summary>
    internal async Task<bool> NewTabAsync(string? shell = null) => await NewScreenAsync(shell, null) is not null;
    internal Task SelectAsync(Guid? id) => ScreenChoices.SelectAsync(id);
    internal (Guid Screen, Guid Pane)? FindLocalPane(Guid session) => ScreenChoices.FindLocalPane(session);
    internal Task CycleViewAsync(int direction) => ScreenChoices.CycleViewAsync(direction);

    internal async Task TakeAsync()
    {
        if (ui.CanTakeControl) await ui.PaneUi.ActiveController.TakeAsync();
        if (!ui.alcPanel.IsVisible && !ui.tools.IsVisible) ui.PaneUi.ActiveTerminal.Focus();
    }
    internal Task SelectViewAsync(Guid? viewId) => ui.Navigate.ShowScreenAsync(viewId);
}
