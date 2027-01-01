using AL.Workspaces;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia;

namespace AL.Desktop;

internal sealed class SavingBindings(TerminalWindow ui)
{
    internal readonly WindowSnapshotMap snapshotMap = new();

    private SnapshotCommands MainSnapshots => field ??= new(ui.snapshotWriter, ui.Seen, ui.Notices, ui.Context.Activity,
        ui.Dialogs, () => ui.ClosingScreens.sessionEmptied, new(static workspace => TerminalWindow.CreateForRestore(workspace, null)));

    private SnapshotCapture SnapshotSource => field ??= new(snapshotMap, ui.Toolbar.tabs, ui.paneState, ui.screenNames, ui.screens,
        new(ui.paneState, ui.controller, ui.PaneUi.identities, ui.Services.SessionProfiles), ui.Panels.CaptureDock);

    private ScreenSelection SelectionCommands => field ??= new(ui.navigation, ui.Seen, ui.LayoutUpdates, ui.Seen,
        () => ui.search.Dismiss(false), ui.PaneUi.DisposeTabPanesAsync, ui.Navigate);

    private RestoredScreens ScreenRegistry => field ??= new(ui.paneState, ui.Toolbar.tabs, ui.PaneUi.identities, ui.screenNames, snapshotMap,
        ui.Seen, ui.PaneUi.RefreshActivePane);

    private RestoredPanes PaneRestore => field ??= new(
        (leaf, generation) => new Pane(leaf, ui.PaneUi.ActivateWorkspacePane, ui.AppearanceUi.committedTheme, ui.InputScopes, PaneAgents.Of(ui.Services))
            { ExpectedGeneration = generation },
        ui.PaneUi.ConfigurePaneMenu, (tab, id, pane, binding) => ui.SessionsUi.AddRecoveryActions(tab, id, pane, binding),
        ui.SessionsUi.RecoverUnavailablePaneAsync, ui.Programs.Catalog, ui.PaneUi.identities, ui.Seen);

    internal WindowRestoration Restoration => field ??= new(ui.Seen, ScreenRegistry, PaneRestore, ui.navigation, ui.screens,
        new(ui.AppearanceUi.CommitTheme, empty => { ui.ClosingScreens.sessionEmptied = empty; ui.ShowsHomeWithoutScreen = true; },
            mode => ui.WindowState = mode, ui.Panels.RestoreDock, () => ui.IsVisible, () => ui.PaneUi.ActiveTerminal.Focus()),
        ui.Seen, ui.statusBar.Activity, ui.Notices);

    internal void ConfigureMainSnapshots()
    {
        ui.Opened += (_, _) => ui.parts.Terminals.Folders.Start(() => ui.Options.RefreshFooters(true));
        // The host reports a profile after the session appears, so a layout saved before that lacks it.
        ui.Services.SessionProfiles.Changed += MarkMainSnapshotDirty;
        ui.Closed += (_, _) => ui.Services.SessionProfiles.Changed -= MarkMainSnapshotDirty;
        MainSnapshots.Configure(ui.Monitoring.ReconcileCpuMembershipAsync);
        ui.PropertyChanged += (_, change) =>
        {
            if (change.Property == Avalonia.Controls.Window.WindowStateProperty) MarkMainSnapshotDirty();
        };
    }
    internal Task QueueFolderWrite() => ui.parts.Terminals.Folders.QueueAsync();
    internal void MarkMainSnapshotDirty() => ui.LayoutUpdates.Changed();

    internal async Task FlushPendingLayoutAsync()
    {
        ui.parts.Terminals.Folders.Stop();
        await MainSnapshots.FlushAsync(HasSavableLayout, static () => Application.Current?.ApplicationLifetime is
            IClassicDesktopStyleApplicationLifetime { Args: null or [] or ["--snapshot-probe", _] });
    }
    internal Task SaveMainLayoutAsync() => MainSnapshots.NameAndSaveAsync();

    internal Task<(Guid? Id, string Message, NoticeSeverity Severity)> SaveMainSnapshotAsync(
        WorkspaceSnapshotKind kind, string? name) => MainSnapshots.SaveAsync(kind, name);

    // Keep an empty layout only when the person closed the last screen.
    internal bool HasSavableLayout => ui.Toolbar.tabs.Views.Count > 0 || ui.ClosingScreens.sessionEmptied;
    internal WorkspaceWindowSnapshot? CaptureForSave() => CaptureLayout(((IWorkspaceWindow)ui).CanCapture);
    internal WorkspaceWindowSnapshot? CaptureMainWindow() => CaptureLayout(true);

    private WorkspaceWindowSnapshot? CaptureLayout(bool canCapture)
    {
        if (canCapture && ui.Toolbar.tabs.Views.Count > 0) ui.ClosingScreens.sessionEmptied = false;
        return SnapshotSource.Capture(canCapture, ui.WindowState, ui.AppearanceUi.themeSelection.Own?.Name,
            ui.Workspace.SessionMarkerId, ui.ClosingScreens.sessionEmptied);
    }

    internal IReadOnlyList<WorkspacePaneRestore> PlanMainRestore(WorkspaceSnapshot snapshot, Guid? paneId) =>
        MainSnapshots.Plan(snapshot, paneId);
    internal Task<string> RestoreMainLayoutAsync(WorkspaceRestoreSelection selection) => MainSnapshots.RestoreAsync(selection);

    internal void CompleteWorkspaceResume() => Restoration.CompleteWorkspaceResume();

    internal Task<PendingRestoredScreen> CreateRestoredScreenAsync(WorkspaceTabSnapshot tab,
        IReadOnlyList<WorkspacePaneRestore> plans, bool preserveIds) => PaneRestore.CreateAsync(tab, plans, preserveIds);

    internal void CheckScreenInstallation(PendingRestoredScreen screen) => ScreenRegistry.Check(screen);
    internal void InstallRestoredScreen(PendingRestoredScreen screen) => ScreenRegistry.Install(screen);

    internal Task AttachRestoredScreenAsync(PendingRestoredScreen screen, bool allowPlaceholder = false,
        Action? resolved = null) => PaneRestore.AttachAsync(screen, allowPlaceholder, resolved);
    internal bool TrySelectScreen(Guid? viewId) => SelectionCommands.TrySelect(viewId);
    internal Task<bool> TryCloseScreenTabAsync(Guid viewId) => SelectionCommands.TryCloseAsync(viewId);
}
