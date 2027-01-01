using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Take the snapshot and the pane folders from the same layout, before reading any stored paths.</summary>
internal sealed class RecipeCapture(WorkspaceContext workspace, IPanes panes, INotices notices,
    Func<Func<bool>> captureProject, Func<WorkspaceSnapshot?> snapshotNow, Func<IEnumerable<IPanes>> members, Func<Guid, Task<WorkspaceBudget>> readBudget)
{
    internal async Task<SessionRecipe?> CaptureAsync()
    {
        if (snapshotNow() is not { } snapshot ||
            snapshot.Windows.All(window => window.Tabs.Length == 0))
        {
            notices.Refuse("Open a screen and finish arranging the session first.");
            return null;
        }
        var sameProject = captureProject();
        var active = panes.ActivePane?.Footer.LastFolder;
        var folders = new Dictionary<Guid, string>();
        var windows = members().ToArray();
        var leaves = snapshot.Windows.SelectMany(w => w.Tabs).SelectMany(t => t.Root.EnumeratePanes()).ToArray();
        foreach (var pane in leaves)
        foreach (var window in windows)
        {
            var folder = window.Views.TryGetValue(pane.Id, out var view) ? view.Footer.LastFolder : null;
            if (string.IsNullOrWhiteSpace(folder)) continue;
            folders[pane.Id] = folder;
            break;
        }
        foreach (var pane in leaves.Where(p => p.Session is not null && !folders.ContainsKey(p.Id)))
        {
            var saved = await TerminalFolders.ResolveAsync(pane.Session, "");
            if (saved.Length > 0) folders[pane.Id] = saved;
        }
        var project = await ProjectFolders.ProposedForAsync(workspace.Id) ??
            (string.IsNullOrWhiteSpace(active) ? LocalFiles.Home : active);
        var limits = await readBudget(workspace.Id);
        if (!sameProject())
        {
            notices.Refuse(CommandAvailability.Outdated);
            return null;
        }
        return SessionRecipe.Capture(snapshot, project, limits, folders);
    }
}
