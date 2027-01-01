namespace AL.Desktop;

/// <summary>Creates the saved session record before showing its first screen.</summary>
internal sealed class CatalogCreation(CatalogWindows windows, SessionOperation gate, IWindowFactory factory,
    IWindowLife life, IDialogs dialogs, IActivity activity, INotices notices, WorkspaceToolHost pages,
    ProjectUpdates projects, Func<Guid, Task> refresh, Action closeReplaced, Func<Exception, bool> expected)
{
    internal async Task CreateSessionAsync(Guid? project, string? firstFolder, Func<bool>? stillCurrent = null)
    {
        if (life.Ending || gate.Opening) return;
        gate.Opening = true;
        try
        {
            var accepted = await WorkspaceSnapshotDialog.NameWithMarkerAsync(dialogs, "New session", "Session name", "Create",
                firstFolder is null ? null : Path.GetFileName(firstFolder), null, firstFolder);
            if (life.Ending || accepted is null) return;
            if (stillCurrent?.Invoke() == false) { notices.Refuse(CommandAvailability.Outdated); return; }
            if (firstFolder is not null) LocalFiles.CheckFolder(firstFolder);
            using var creating = activity.Begin("Creating session…");
            var (name, markerId) = accepted.Value;
            var context = WorkspaceContext.Create();
            context.DisplayName = name;
            context.SessionMarkerId = markerId;
            await Task.Run(() =>
            {
                if (project is Guid projectId) WorkspaceStorage.Projects().Assign(context.Id, projectId, name);
                else WorkspaceStorage.Catalog().Create(context.Id, name);
            });
            if (project.HasValue) await projects.ReloadAfterChangeAsync();
            if (life.Ending) return;
            var window = factory.Create(new(context) { OpensFirstScreen = true, Folder = firstFolder });
            window.ShowBeside(windows.Visible.Own);
            if (pages.Current == "Sessions") await refresh(context.Id);
            closeReplaced();
        }
        catch (Exception failure) when (expected(failure))
        {
            if (!life.Ending) notices.Post($"Could not create session. {failure.Message}", NoticeSeverity.Failure);
        }
        finally { gate.Opening = false; }
    }
}
