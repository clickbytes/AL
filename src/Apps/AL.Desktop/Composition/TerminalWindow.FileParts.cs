namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    internal const string FilesPage = FileBrowser.Name;
    internal FileBrowser Browser => field ??= new(tools, paneState, Seen, Seen, Navigate, InputScopes, Notices,
        () => CaptureCommandTarget(ActiveViewId), target => CommandBlocker(target) is null,
        () => inspectorDock.IsVisible && rightDock.Shows(DockToolIds.Files) ? dockFiles.Panel : null);
    private FilesView files => Browser.View;
    internal bool ShowingFiles => Browser.Showing;

    private FolderTerminals FolderShells => field ??= new(Seen, Context.Opener, Notices, statusBar.Activity,
        (title, message, action) => Dialogs.ConfirmAsync(title, message, action, ConfirmationKind.Neutral),
        () => tools.IsVisible, () => defaultShell ?? WorkspaceTabs.Preferred(controller.Shells), CaptureFolderSplit, NoRoomToSplit);
    private FileLocations Locations => field ??= new(Seen, Dialogs, Notices, Browser, FolderShells,
        Services.Accounts, Services.SignIns, (folder, current) => CreateSessionAsync(null, folder, current),
        launch => StartAgentAsync(launch));
    private FileCollection Collection => Basket.Collection;
    private FileBasket Basket => field ??= new(Workspace, Browser, Locations, Seen, Notices, Picker, Dialogs,
        statusBar.Activity, () => RemoteLocationBlocker(ActiveController) is null ? ActivePane?.Footer.LastFolder : null,
        SendToAsync);
    private FileMenu FileMenu => field ??= new(Browser, Seen, Notices, Basket, Locations, FolderShells, SendToAsync,
        LocationAvailability, () => new ScreenOptionsMenu(new ThemeColors(shownTheme), currentAppearance), () => Clipboard);

    private FilesView BuildFiles()
    {
        var palette = new FilesPalette(Text, Muted, Accent, ThemeBorder, Surface, ThemeBackground, ThemeSelected);
        var actions = new FilesActions(Dialogs, () => ShowingFiles, Browser.InsertFilePathsAsync, FolderShells.OpenShellHereAsync);
        Browser.Attach(new FilesView(palette, actions, tools.Leave));
        files.MenuRequested += FileMenu.ShowFilesMenu;
        files.DockRequested += MoveFilesToDock;
        files.FolderOpened += folder => Basket.Collection.Remember(folder);
        files.Copies.StopWith(this);
        return files;
    }

    private FolderSplit? CaptureFolderSplit() =>
        CaptureSplit(WorkspaceAxis.Horizontal) is { } target
            ? new(target.Layout, (shell, folder, refuse) =>
                SplitAsync(target, PaneStart.Shell(shell, target.Domain, Shells, folder), refuse)) : null;

    private void OpenPaneFolder(Guid? pane, string path) => Browser.OpenPaneFolder(pane, path);
    private Task EnterFilesAsync() => Browser.EnterFilesAsync();
    private IEnumerable<WorkspaceCommand> CommandsForFiles() => FileMenu.CommandsForFiles();
    private Task ShowBasketAsync() => Basket.ShowBasketAsync();
    private Task RecentFoldersAsync() => Basket.RecentFoldersAsync();
    private static bool LocationFailure(Exception failure) => FileLocations.CanReport(failure);
    private void RevealLocation(TerminalLocation path, bool folder) => Locations.RevealLocation(path, folder);
    private Task OpenLocationAsync(TerminalLocation path, bool folder) => Locations.OpenLocationAsync(path, folder);
    private Task RunLocationActionAsync(TerminalLocation path, bool folder, FileAction action) =>
        Locations.RunLocationActionAsync(path, folder, action);

    private Func<bool> CaptureLocationTarget()
    {
        var current = CapturePaletteTarget(ActiveViewId);
        var page = tools.Current;
        return () => page == tools.Current && current();
    }

    private FileAvailability LocationAvailability()
    {
        var layout = Phases.IsChangingLayout ? CommandAvailability.Busy : null;
        var shell = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        var terminalBlocker = LaunchBlocker ?? (shell is null || !ShellSelection.CanStart(shell, controller.Shells)
            ? "Choose an available shell first." : null);
        return new FileAvailability(terminalBlocker,
            terminalBlocker ?? layout ?? (CaptureSplit(WorkspaceAxis.Horizontal) is null ? NoRoomToSplit : null),
            terminalBlocker ?? (CanCreateWorkspace ? null : "A new session cannot be created now."),
            LaunchBlocker ?? (discoveringCli ? CommandAvailability.Busy :
                Services.Accounts.CommandProfiles().Count == 0 ? "Add an agent account first." : null),
            terminalBlocker ?? layout);
    }
}
