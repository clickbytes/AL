using AL.Workspaces;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private DockFiles dockFiles = null!;

    private DockFiles BuildDockFiles(FilesPalette palette) =>
        dockFiles = new DockFiles(palette, () => tools.Open(FilesPage),
            () => CliDialogs.PickFolderAsync("Choose a local folder"), async path =>
        {
            try
            {
                await FilesActions.PreviewAsync(this, new(path), () => !closing && inspectorDock.IsVisible &&
                    !tools.IsVisible && rightDock.Current == WorkspaceDockView.Files && dockFiles.Panel.Current?.Path == path);
            }
            catch (Exception failure) when (LocationFailure(failure)) { Refuse(failure.Message); }
        });

    private void MoveFilesToDock(FilePanel source)
    {
        if (!ShowingFiles || !tools.CanReturnToTerminal() || source.Folder is null)
        {
            Refuse("Open a terminal before moving Files to the right dock.");
            return;
        }
        dockFiles.Adopt(source);
        tools.ReturnToTerminal();
        ShowDock(WorkspaceDockView.Files);
        dockFiles.Panel.FocusList();
    }

    private void FollowDockFolder() => dockFiles.Follow(RemoteLocationBlocker(ActiveController) is null
        ? (ActivePane?.Footer ?? primaryFooter).LastFolder : null);
}
