using AL.Workspaces;

namespace AL.Desktop;

// A failed restore owns only the observer windows it created.
internal static class WorkspaceRestoreCoordinator
{
    private static readonly HashSet<Guid> Resuming = [];

    /// <param name="neighbour">The first window opens as a session tab beside this one. The others open on their own.</param>
    /// <param name="ownPlace">It keeps the state of the saved layout instead of the one of its neighbour.</param>
    internal static async Task<IReadOnlyList<TerminalWindow>> OpenAsync(WorkspaceContext workspace,
        WorkspaceRestoreSelection selection, IReadOnlyList<WorkspacePaneRestore> plans, Func<bool> canceled,
        bool resume = false, TerminalWindow? neighbour = null, bool ownPlace = false)
    {
        if (selection.Snapshot.Info.WorkspaceId != workspace.Id)
            throw new InvalidOperationException("The selected layout belongs to another session.");
        if (resume)
        {
            if (selection.PaneId is not null) throw new InvalidDataException("Opening a session requires the full layout.");
            lock (Resuming)
                if (!Resuming.Add(workspace.Id))
                    throw new InvalidOperationException("This session is already being opened.");
        }
        var created = new List<TerminalWindow>();
        var prepared = new List<TerminalWindow.PreparedWindow>();
        try
        {
            var selected = SelectedWindows(selection).ToArray();
            var replaced = WorkspaceWindowLimit.Replaceable(workspace);
            if (WorkspaceWindowLimit.Refusal(workspace, selected.Length, replaced) is { } refusal)
                throw new InvalidOperationException(refusal);
            foreach (var window in selected)
            {
                if (canceled()) throw new InvalidOperationException("The source session was closed.");
                var result = await TerminalWindow.PrepareRestoredWindowAsync(window, plans, workspace, resume,
                    created.Count == 0 ? neighbour : null, ownPlace, neighbour?.Services);
                created.Add(result.Window);
                prepared.Add(result);
                ValidateAttempt();
            }
            if (created.Count == 0) throw new InvalidDataException("This layout has no matching window.");
            foreach (var window in prepared)
            {
                await window.Attach();
                ValidateAttempt();
            }
            if (selection.PaneId is null) workspace.SessionMarkerId = selection.Snapshot.Windows[0].MarkerId;
            foreach (var window in created) window.CompleteWorkspaceResume();
            if (WorkspaceWindowLimit.Refusal(workspace, 0) is not null) replaced?.CloseReplaced();

            void ValidateAttempt()
            {
                if (canceled() || created.Any(view => !view.IsVisible || ((IWorkspaceWindow)view).IsClosing))
                    throw new InvalidOperationException("A session window was closed during restore.");
                // Other windows of the session can open, and the empty one can receive a screen, meanwhile.
                if (WorkspaceWindowLimit.Refusal(workspace, 0, replaced) is { } full)
                    throw new InvalidOperationException(full);
            }
        }
        catch
        {
            await Task.WhenAll(created.Select(window => window.CloseForRestoreRollbackAsync()));
            throw;
        }
        finally
        {
            if (resume)
                lock (Resuming) Resuming.Remove(workspace.Id);
        }

        // Only committed windows may request input. A failed attachment must roll back as an observer.
        await TerminalWindow.RestoreControlAsync(created, resume);
        return created;
    }

    private static IEnumerable<WorkspaceWindowSnapshot> SelectedWindows(WorkspaceRestoreSelection selection)
    {
        if (selection.PaneId is not Guid requested) return selection.Snapshot.Windows;
        foreach (var window in selection.Snapshot.Windows)
        foreach (var tab in window.Tabs)
        {
            var pane = tab.Root.EnumeratePanes().FirstOrDefault(pane => pane.Id == requested);
            if (pane is null) continue;
            return [window with
            {
                ActiveTabId = tab.Id,
                Tabs = [tab with { Root = pane, ActivePaneId = requested }],
                ScreenLayout = null
            }];
        }
        throw new InvalidDataException("The requested pane is missing from this layout.");
    }
}
