using AL.Workspaces;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly DispatcherTimer folderTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly Dictionary<WorkspaceSessionLink, string> lastFolders = [];
    private Task folderWrite = Task.CompletedTask;

    private void ConfigureFolderTracking()
    {
        Opened += (_, _) => folderTimer.Start();
        folderTimer.Tick += (_, _) =>
        {
            if (!closing && !Phases.IsRestoringLayout && !tools.IsVisible) RefreshFooters(true);
            if (!closing && !Phases.IsRestoringLayout && folderWrite.IsCompleted) _ = QueueFolderWrite();
        };
    }

    private Task QueueFolderWrite()
    {
        var candidates = new Dictionary<WorkspaceSessionLink, string>();
        void Collect(SessionController owner)
        {
            if (owner.ActiveWriter is null || owner.Current is not { Exited: false } live ||
                owner.Generation == Guid.Empty || TerminalFolders.Suggest(live.Shell, owner.Frame) is not { } path)
                return;
            candidates[new(owner.Generation, live.Id)] = path;
        }

        Collect(controller);
        foreach (var pane in panes.Values) Collect(pane.Controller);
        var prior = folderWrite;
        return folderWrite = Task.Run(async () =>
        {
            await prior;
            foreach (var (link, folder) in candidates)
            {
                if (lastFolders.GetValueOrDefault(link) == folder) continue;
                try
                {
                    if (TerminalFolders.Save(WorkspaceStorage.Folders(), link, folder))
                        lastFolders[link] = folder;
                }
                catch (Exception e) when (TerminalArchiveMaintenance.Expected(e)) { /* Retry at next sample. */ }
            }
        });
    }
}
