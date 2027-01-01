namespace AL.Desktop;

/// <summary>A session name and marker belong to every window of the session.</summary>
internal sealed class ExplorerSessionName(WindowPhases phases, WorkspaceContext workspace, WorkspaceStores stores,
    IDialogs dialogs, IActivity activity, INotices notices, WorkspaceToolHost pages)
{
    internal async Task RenameAsync(Func<IEnumerable<(WorkspaceContext Workspace, ILayoutSaver Layout)>> all,
        Action<Guid, string> renamed, Func<Guid, Task> refreshCatalog, Func<Exception, bool> storageFailure)
    {
        if (phases.IsClosing || phases.IsRestoringLayout) return;
        var accepted = await WorkspaceSnapshotDialog.NameWithMarkerAsync(dialogs, "Rename session", "Session name", "Rename",
            workspace.DisplayName, workspace.SessionMarkerId);
        if (phases.IsClosing || accepted is null) return;
        var (name, markerId) = accepted.Value;
        try
        {
            using var renaming = activity.Begin("Renaming session…");
            await Task.Run(() => stores.Catalog().SetName(workspace.Id, name));
            foreach (var window in all().Where(window => window.Workspace.Id == workspace.Id))
            {
                window.Workspace.SessionMarkerId = markerId;
                window.Layout.Changed();
            }
            renamed(workspace.Id, name);
            if (!phases.IsClosing && pages.Current == "Sessions") await refreshCatalog(workspace.Id);
        }
        catch (Exception failure) when (storageFailure(failure))
        {
            if (!phases.IsClosing) notices.Post($"Could not rename session. {failure.Message}", NoticeSeverity.Failure);
        }
    }
}
