using AL.Workspaces;

namespace AL.Desktop;

internal sealed class DockFileActions(
    WorkspaceToolHost tools, IDialogs dialogs, INotices notices, IPanes panes,
    Func<bool> showingFiles, Action openFiles, Action<string> showDock, Func<bool> visible,
    Func<string, Func<bool>, Task> preview, Func<Exception, bool> expectedFailure, Func<bool> local)
{
    internal DockFiles View { get; private set; } = null!;

    internal DockFiles Build(FilesPalette palette) =>
        View = new DockFiles(palette, openFiles,
            () => dialogs.PickFolderAsync("Choose a local folder"), async path =>
        {
            try
            {
                var current = View.Capture();
                await preview(path, () => current() && visible() && !tools.IsVisible && View.Panel.Current?.Path == path);
            }
            catch (Exception failure) when (expectedFailure(failure)) { notices.Refuse(failure.Message); }
        });

    internal void MoveToDock(FilePanel source)
    {
        if (!showingFiles() || !tools.CanReturnToTerminal() || source.Folder is null)
        {
            notices.Refuse("Open a terminal before moving Files to the right dock.");
            return;
        }
        View.Adopt(source);
        tools.ReturnToTerminal();
        showDock(DockToolIds.Files);
        View.Panel.FocusList();
    }

    internal void Follow() => View.Follow(local()
        ? panes.ActivePane?.Footer.LastFolder : null);
}
