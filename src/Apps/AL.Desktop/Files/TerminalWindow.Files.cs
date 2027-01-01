namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    internal const string FilesPage = "Files";
    private FilesView files = null!;
    private CommandTarget? filesTarget;
    private (string Folder, string? Select)? requestedLocation;

    internal bool ShowingFiles => !closing && tools.Current == FilesPage;

    private FilesView BuildFiles()
    {
        files = new FilesView(new FilesPalette(Text, Muted, Accent, ThemeBorder, Surface, ThemeBackground, ThemeSelected),
            new FilesActions(this, InsertFilePathsAsync, OpenShellHereAsync, () => CliDialogs.PickFolderAsync("Choose a local folder")),
            tools.Leave);
        files.MenuRequested += ShowFilesMenu;
        files.DockRequested += MoveFilesToDock;
        files.FolderOpened += folder => Collection.Remember(folder);
        files.Copies.StopWith(this);
        tools.GotFocus += (_, e) =>
        {
            if (ShowingFiles && e.Source == tools) files.FocusPanel();
        };
        return files;
    }

    private void OpenPaneFolder(Guid? pane, string path)
    {
        if (pane is not { } id || BlocksTerminalInput) return;
        ActivateWorkspacePane(id);
        if (ActiveLayout?.ActivePaneId != id) return;
        requestedLocation = (path, null);
        tools.Open(FilesPage);
    }

    private Task EnterFilesAsync()
    {
        if (requestedLocation is null && inspectorDock.IsVisible &&
            rightDock.Shows(AL.Workspaces.WorkspaceDockView.Files) && !files.Busy)
            files.AdoptPanel(dockFiles.Panel);
        filesTarget = CaptureCommandTarget(ActiveViewId);
        var request = requestedLocation;
        requestedLocation = null;
        return files.EnterAsync((ActivePane?.Footer ?? primaryFooter).LastFolder, request?.Folder, request?.Select);
    }

    private async Task InsertFilePathsAsync(IReadOnlyList<string> paths)
    {
        if (!ShowingFiles || filesTarget is not { } target || CommandBlocker(target) is not null ||
            !tools.CanReturnToTerminal() || target.Writer is null)
        {
            Notify("Return to a writable terminal and reopen Files to insert paths.", NoticeSeverity.Warning);
            return;
        }
        var view = ActiveTerminal;
        var owner = ActiveController;
        tools.ReturnToTerminal();
        if (ActiveTerminal != view || ActiveController != owner || owner.ActiveWriter != target.Writer)
        {
            Notify("The active terminal changed. No paths were inserted.", NoticeSeverity.Warning);
            return;
        }
        await view.InsertPathsAsync(paths);
    }

    private async Task OpenShellHereAsync(string folder)
    {
        if (LaunchBlocker is { } reason) { Notify(reason, NoticeSeverity.Warning); return; }
        var current = CaptureLocationTarget();
        if (!await ConfirmAsync("New terminal", $"Start the default shell in {folder}?", "Start", ConfirmationKind.Neutral)) return;
        if (!current()) { Refuse(CommandAvailability.Outdated); return; }
        LocalFiles.CheckFolder(folder);
        await NewScreenAsync(null, folder);
    }
}
