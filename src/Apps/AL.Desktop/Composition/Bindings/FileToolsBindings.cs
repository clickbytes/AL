using AL.Extensions;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed class FileToolsBindings(TerminalWindow ui)
{
    internal FileBrowser Browser => field ??= new(ui.tools, ui.paneState, ui.Seen, ui.Seen, ui.Navigate, ui.InputScopes, ui.Notices,
        () => ui.InputUi.CaptureCommandTarget(ui.InputUi.ActiveViewId), target => ui.InputUi.CommandBlocker(target) is null,
        () => ui.Toolbar.inspectorDock.IsVisible && ui.Panels.rightDock.Shows(DockToolIds.Files) ? ui.Panels.dockFiles.Panel : null,
        () => CaptureProjectTool(DesktopFeature.Files));

    internal FilesView files => Browser.View;
    internal bool ShowingFiles => Browser.Showing;

    private FolderTerminals FolderShells => field ??= new(ui.Seen, ui.Context.Opener, ui.Notices, ui.statusBar.Activity,
        (title, message, action) => ui.Dialogs.ConfirmAsync(title, message, action, ConfirmationKind.Neutral),
        () => ui.tools.IsVisible, () => ui.Programs.defaultShell ?? WorkspaceTabs.Preferred(ui.controller.Shells), CaptureFolderSplit, PaneUiBindings.NoRoomToSplit);

    internal FileLocations Locations => field ??= new(ui.Seen, ui.Dialogs, ui.Notices, Browser, FolderShells,
        ui.Services.Accounts, ui.Services.SignIns, (folder, current) => ui.SessionsUi.CreateSessionAsync(null, folder, current),
        launch => ui.Agents.StartAgentAsync(launch));
    internal FileCollection Collection => Basket.Collection;

    private FileBasket Basket => field ??= new(ui.Workspace, Browser, Locations, ui.Notices, ui.Picker, ui.Dialogs,
        ui.statusBar.Activity, () => AppearanceUiBindings.RemoteLocationBlocker(ui.PaneUi.ActiveController) is null ? ui.PaneUi.ActivePane?.Footer.LastFolder : null,
        SendToAsync);

    private FileMenu FileMenu => field ??= new(Browser, ui.Notices, Basket, Locations, FolderShells, SendToAsync,
        LocationAvailability, () => new ScreenOptionsMenu(new ThemeColors(ui.AppearanceUi.shownTheme), ui.AppearanceUi.currentAppearance), () => ui.Clipboard,
        new FileIntegrations(ui.Dialogs, ui.Picker, ui.statusBar.Activity, ui.Notices,
            () => CaptureProjectTool(DesktopFeature.AskAl), text => ui.AssistantUi.assistant?.OfferFileDraft(text, ui.tools.Leave) == true));

    internal FilesView BuildFiles()
    {
        var palette = new FilesPalette(ui.Text, ui.Muted, ui.Accent, ui.AppearanceUi.ThemeBorder, ui.Surface, ui.AppearanceUi.ThemeBackground, ui.AppearanceUi.ThemeSelected);
        var actions = new FilesActions(ui.Dialogs, () => ShowingFiles, Browser.InsertFilePathsAsync,
            FolderShells.OpenShellHereAsync, Browser.Capture, ui.Notices);
        var places = new FilePlaces(ui.Picker, () => Collection, ProjectPlaces, FileTerminalPlaces);
        Browser.Attach(new FilesView(palette, actions, ui.tools.Leave, places, () => ui.AppearanceUi.shownTheme, ShowBasketAsync));
        files.MenuRequested += FileMenu.ShowFilesMenu;
        files.DockRequested += ui.Panels.MoveFilesToDock;
        files.FolderOpened += folder => Basket.Collection.Remember(folder);
        files.Copies.StopWith(ui);
        return files;
    }

    private IEnumerable<(string Name, string Path)> ProjectPlaces()
    {
        if (ui.SessionsUi.projectCatalog is not { } catalog) yield break;
        foreach (var project in catalog.Projects)
            if (ui.SessionsUi.projectFolders.TryGetValue(project.Id, out var path))
                yield return (project.Name, path);
    }

    private IEnumerable<FileTerminalPlace> FileTerminalPlaces()
    {
        string? Local(Pane? pane) => pane is not null &&
            AppearanceUiBindings.RemoteLocationBlocker(pane.Controller) is null ? pane.Footer.LastFolder : null;
        yield return new FileTerminalPlace("Active pane", () => Local(ui.PaneUi.ActivePane));
        foreach (var (screen, layout) in ui.paneState.Layouts)
        foreach (var item in layout.Panes)
        {
            if (!ui.paneState.Views.TryGetValue(item.PaneId, out var pane)) continue;
            yield return new FileTerminalPlace(ui.InputUi.PalettePaneLabel(screen, item.PaneId),
                () => ui.paneState.Views.GetValueOrDefault(item.PaneId) == pane ? Local(pane) : null);
        }
    }

    private FolderSplit? CaptureFolderSplit() =>
        ui.PaneUi.CaptureSplit(WorkspaceAxis.Horizontal) is { } target
            ? new(target.Layout, (shell, folder, refuse) =>
                ui.PaneUi.SplitAsync(target, PaneStart.Shell(shell, target.Domain, ui.Programs.Shells, folder), refuse)) : null;

    internal void OpenPaneFolder(Guid? pane, string path)
    {
        if (ui.settings.Current.IsEnabled(DesktopFeature.Files)) Browser.OpenPaneFolder(pane, path);
    }
    internal Task EnterFilesAsync() => Browser.EnterFilesAsync();
    internal IEnumerable<WorkspaceCommand> CommandsForFiles() => FileMenu.CommandsForFiles();
    private Task ShowBasketAsync() => Basket.ShowBasketAsync();
    private Task RecentFoldersAsync() => Basket.RecentFoldersAsync();
    internal static bool LocationFailure(Exception failure) => FileLocations.CanReport(failure);
    private void RevealLocation(TerminalLocation path, bool folder) => Locations.RevealLocation(path, folder);
    internal Task OpenLocationAsync(TerminalLocation path, bool folder) => Locations.OpenLocationAsync(path, folder);

    private Task RunLocationActionAsync(TerminalLocation path, bool folder, FileAction action) =>
        Locations.RunLocationActionAsync(path, folder, action);

    internal Func<bool> CaptureLocationTarget()
    {
        var current = ui.InputUi.CapturePaletteTarget(ui.InputUi.ActiveViewId);
        var page = ui.tools.Current;
        return () => page == ui.tools.Current && current();
    }

    internal FileAvailability LocationAvailability()
    {
        var layout = ui.Phases.IsChangingLayout ? CommandAvailability.Busy : null;
        var shell = ui.Programs.defaultShell ?? WorkspaceTabs.Preferred(ui.controller.Shells);
        var terminalBlocker = ui.InputUi.LaunchBlocker ?? (shell is null || !ShellSelection.CanStart(shell, ui.controller.Shells)
            ? "Choose an available shell first." : null);
        return new FileAvailability(terminalBlocker,
            terminalBlocker ?? layout ?? (ui.PaneUi.CaptureSplit(WorkspaceAxis.Horizontal) is null ? PaneUiBindings.NoRoomToSplit : null),
            terminalBlocker ?? (ui.InputUi.CanCreateWorkspace ? null : "A new session cannot be created now."),
            ui.InputUi.LaunchBlocker ?? (ui.Programs.discoveringCli ? CommandAvailability.Busy :
                ui.Services.Accounts.CommandProfiles().Count == 0 ? "Add an agent account first." : null),
            terminalBlocker ?? layout);
    }

    private HandoffPicker Handoffs => field ??= new(ui.Seen, ui.controller, ui.Navigate, ui.Context.Opener, ui.Picker, ui.Dialogs,
        ui.Notices, ui.tools, ui.Services.Accounts, ui.Services.SignIns,
        new(ui.Seen, ui.Seen, ui.Dialogs, ui.statusBar.Activity, ui.Notices, ui.InputScopes, ui.tools, ui.AssistantUi.CaptureToolPane),
        new(ui.InputUi.PalettePaneLabel, () => ShowingFiles ? files.Context.Here : null, launch => ui.Agents.StartAgentAsync(launch),
            text => ShowScratchpadAsync(text), ui.ScreenUi.FindLocalPane, id => ui.ScreenUi.SelectAsync(id)));

    private SessionNotes Notes => field ??= new(ui.Workspace, ui.Seen, ui.Notices, ui.Dialogs, Handoffs,
        () => ui.ClientSize.Height, ui.InputUi.PaletteSessionLabel);
    private TaskReview Review => field ??= new(ui.Workspace, ui.Seen, ui.paneState, ui.Dialogs, ui.tools, ui.AssistantUi.CaptureToolPane, Handoffs,
        () => CaptureProjectTool(DesktopFeature.TaskReview));

    internal Task SendToAsync(Handoff content) => Handoffs.SendToAsync(content);
    private Task ShowScratchpadAsync(string? append = null) => Notes.ShowAsync(append);

    private ContextActions ContextTools => field ??= new(ui.Seen, ui.paneState, ui.Picker, ui.Dialogs, ui.Notices, ui.tools, ui.parts.Tools.Ports,
        ui.navigation, ui.Seen, ui.Seen, Notes, Handoffs, Review,
        new(AppearanceUiBindings.RemoteLocationBlocker, ui.PaneUi.ActivePaneHandle, ui.AppearanceUi.CommandsForLocation, ui.AppearanceUi.FindLocationsAsync),
        new(ui.AssistantUi.OpenVoiceAsync, ShowBasketAsync, RecentFoldersAsync, WatchTerminalAsync, CompareOutputAsync,
            ShowDiagnosticsAsync, SaveRecipeAsync, StartRecipeAsync), feature => ui.settings.Current.IsEnabled(feature),
        feature => ui.Options.Features.Capture(feature));
    internal IEnumerable<WorkspaceCommand> ProductivityActions() => ContextTools.ProductivityActions();
    internal IEnumerable<WorkspaceCommand> MenuContext(IPaneHandle pane, LocationHit? hit) => ContextTools.MenuContext(pane, hit);

    internal Task ShowContextAsync(TerminalView view) => ContextTools.ShowContextAsync(view);
    internal Task ReviewGitAsync(string? commit, TerminalLocation? source = null) => ContextTools.ReviewGitAsync(commit, source);

    private OutputInspector OutputInspector => field ??= new(ui.Seen, ui.paneState, ui.Notices, ui.Dialogs, ui.statusBar.Activity,
        ui.tools, ui.InputUi.PalettePaneLabel, AppearanceUiBindings.RemoteLocationBlocker, location => ui.AppearanceUi.UsePathAsync(location, OpenLocationAsync),
        () => ui.Options.Features.Capture(DesktopFeature.OutputComparison));

    private WatchNavigation WatchNavigation => field ??= new(ui.Seen, ui.controller, ui.paneState, ui.Seen, ui.Navigate, ui.Notices,
        id => ui.PaneUi.restoredPaneBindings.GetValueOrDefault(id)?.Session, ui.SessionsUi.GoToSessionAsync, id => ui.ScreenUi.SelectAsync(id));

    private TerminalWatchController OutputWatch => field ??= BindOutputWatch();
    internal WatchedTerminal? watched => OutputWatch.Current;

    private TerminalWatchController BindOutputWatch()
    {
        var watch = new TerminalWatchController(ui.Seen, ui.paneState, ui.Seen, ui.Dialogs, ui.Notices, ui.tools, ui.Services.AgentStates,
            ui.PaneUi.NewPaneController, ui.Panels.RefreshDockWatch, GoToWatchedAsync);
        ui.Closed += (_, _) => watch.Dispose();
        return watch;
    }
    private Task CompareOutputAsync() => OutputInspector.CompareOutputAsync();
    private Task ShowDiagnosticsAsync() => OutputInspector.ShowDiagnosticsAsync();
    internal Task WatchTerminalAsync() => OutputWatch.WatchTerminalAsync();
    internal void StopWatch(WatchedTerminal? watch) => OutputWatch.StopWatch(watch);
    internal Task GoToWatchedAsync(WatchedTerminal watch) => WatchNavigation.GoToWatchedAsync(watch);
    internal ExtensionPresenter Extensions => field ??= new(ui.extensionHost);
    internal IReadOnlyList<ExtensionPackage> registeredExtensions => Extensions.Packages;

    internal Task ChooseExtensionsAsync()
    {
        var screen = ui.Screens.ScreenFromWindow(ui);
        var height = screen is null ? 470 : Math.Clamp(screen.WorkingArea.Height / screen.Scaling - 60, 260, 470);
        return new ExtensionDialog(Extensions, ui.Dialogs, ui.Context.Brushes, ui.Seen, ui.Seen, ui.controller, ui.Context.Opener, ui.Programs.launchDefaults)
            .ShowAsync(height, ui.RequestedThemeVariant);
    }

    private RecipeEditor Recipes => field ??= new(ui.SessionsUi.sessionOperation, ui.Seen, ui.Seen, ui.Dialogs, ui.Notices,
        ui.Services.Accounts, ui.Programs.Launch, () => ui.InputUi.CanCreateWorkspace, TerminalWindow.IsMainSnapshotFailure,
        () => CaptureProjectTool(DesktopFeature.Recipes),
        new(ui.Workspace, ui.paneState, ui.Notices, () => ui.Workspace.IsChangingLayout(ui) ? null : CaptureRecipeLayout(),
            () => ui.Workspace.OpenWindows.OfType<TerminalWindow>().Select(window => window.Context.Panes),
            ui.Monitoring.ReadWorkspaceCpuPolicyAsync), new(ui.statusBar.Activity, OpenRecipeWindowsAsync, TerminalWindow.IsMainSnapshotFailure));

    private Func<bool> CaptureProjectTool(DesktopFeature feature)
    {
        var allowed = ui.Options.Features.Capture(feature);
        var workspace = ui.Workspace.Id;
        var project = ui.SessionsUi.ProjectFor(workspace)?.Id;
        var folder = project is Guid id ? ui.SessionsUi.projectFolders.GetValueOrDefault(id) : null;
        return () => allowed() && !ui.closing && ui.Workspace.Id == workspace && ui.SessionsUi.ProjectFor(workspace)?.Id == project &&
            (project is not Guid key || ui.SessionsUi.projectFolders.GetValueOrDefault(key) == folder);
    }
    private Task SaveRecipeAsync() => Recipes.SaveRecipeAsync();
    private Task StartRecipeAsync() => Recipes.StartRecipeAsync();
    private WorkspaceSnapshot? CaptureRecipeLayout() => ui.Workspace.Capture(ui, WorkspaceSnapshotKind.Automatic, null);

    private async Task<RecipeDestination[]> OpenRecipeWindowsAsync(WorkspaceContext context, WorkspaceSnapshot snapshot,
        Func<bool> canceled)
    {
        var plans = WindowRestorePlanner.Plan(snapshot, null, ui.controller);
        var windows = await WorkspaceRestoreCoordinator.OpenAsync(context,
            new WorkspaceRestoreSelection(snapshot, null), plans, canceled, resume: true, neighbour: ui);
        return windows.Select(window => window.FileTools.RecipeTarget()).ToArray();
    }
    private WorkspacePaneSnapshot? RecipeBinding(Guid id) => ui.PaneUi.restoredPaneBindings.GetValueOrDefault(id);

    private RecipeDestination RecipeTarget() => new(ui.paneState, ui.statusBar.Activity, ui.Notices, ui.Seen,
        RecipeBinding, CaptureRecipeLayout, ui.Monitoring.Budgets.Inherited.Invalidate, ui.Monitoring.ReconcileCpuMembershipAsync,
        new(ui.paneState, ui.Seen, ui.Seen, RecipeBinding, async (launch, id) => await ui.Agents.StartAgentAsync(launch, id) is not null,
            async (tab, id, folder) => await ui.SessionsUi.StartRestoredMainProfileAsync(tab, id, folder) is not null),
        new(ui.paneState, ui.Seen, ui.Seen, ui.Seen, ui.Dialogs, ui.Notices, ui.Navigate, ui.InputScopes, id => ui.Saving.TrySelectScreen(id),
            ui.SessionsUi.FocusWorkspace, ui.Programs.ShellChoiceName));
}
