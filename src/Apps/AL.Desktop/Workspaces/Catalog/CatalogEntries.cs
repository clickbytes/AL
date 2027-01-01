using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Reads open sessions and edits saved records. Confirmed deletions recheck the active page and ownership.</summary>
internal sealed class CatalogEntries(CatalogWindows windows, IWindowLife life, IDialogs dialogs, WorkspaceToolHost pages,
    Func<Task<SessionHostInventory?>> readInventory, Func<Guid, bool> heldOpen, Action<Guid, string> rename,
    Func<Exception, bool> expected)
{
    internal async Task<LiveSessions> ReadLiveSessionsAsync()
    {
        var host = await readInventory();
        return new(host, windows.Visible.All.GroupBy(window => window.Workspace.Id)
            .ToDictionary(group => group.Key, Describe));

        static OpenSession Describe(IGrouping<Guid, IOpenWindow> windows)
        {
            var layouts = windows.Where(window => !window.Phases.IsRestoringLayout)
                .Select(window => window.Parts.Sessions.Snapshots.Capture()).OfType<WorkspaceWindowSnapshot>().ToArray();
            var ended = windows.SelectMany(window => window.Panes.Views)
                .Where(pane => pane.Value.Controller.Current is { Exited: true }).Select(pane => pane.Key).ToHashSet();
            return new(windows.First().Workspace.DisplayName,
                layouts.Length == 0 ? null : layouts.SelectMany(layout => layout.Tabs).ToArray(), ended);
        }
    }

    internal async Task<string> RenameSavedSessionAsync(Guid id, string name)
    {
        // A session that a window holds can be new and not saved yet. Any other one without a record was removed.
        var held = windows.Visible.Own.Workspace.Id == id || windows.Visible.All.Any(window => window.Workspace.Id == id) ||
            heldOpen(id);
        try
        {
            if (!await Task.Run(() =>
            {
                var catalog = WorkspaceStorage.Catalog();
                if (!held) return catalog.Rename(id, name);
                // One step: the first automatic save of the window can write the record meanwhile.
                catalog.SetName(id, name);
                return true;
            }))
                return "This saved session was already removed.";
        }
        catch (Exception failure) when (expected(failure))
        {
            return $"Could not rename the session. {failure.Message}";
        }
        rename(id, name);
        return "Session renamed.";
    }

    // Null once the layout is saved; otherwise what the page says.

    internal async Task<string?> SaveSessionLayoutAsync(Guid id)
    {
        const string closed = "Open this session to save a layout.";
        IOpenWindow? Holder() => windows.Holder(id);
        if (life.Ending || Holder() is null) return closed;
        var name = await WorkspaceSnapshotDialog.NameAsync(dialogs, initial: DateTime.Now.ToString("g"));
        if (name is null || life.Ending) return "";
        if (Holder() is not { } window) return closed;
        var (saved, message, _) = await window.Parts.Sessions.Snapshots.Save(WorkspaceSnapshotKind.Named, name);
        return saved is null ? message : null;
    }

    internal async Task<string> DeleteSavedLayoutAsync(WorkspaceSnapshotInfo entry)
    {
        if (life.Ending) return "This saved layout is unavailable.";
        if (!await dialogs.ConfirmAsync("Delete saved layout?",
            $"Delete “{SessionLayoutsSection.Title(entry)}”? Running terminals stay open.", "Delete saved layout",
            ConfirmationKind.Destructive, WorkspaceIcon.Trash))
            return "Saved layout kept.";
        if (life.Ending || pages.Current != "Sessions") return "Saved layout kept.";
        return await Task.Run(() => WorkspaceStorage.Open().Delete(entry.Id, entry.WorkspaceId))
            ? "Saved layout deleted." : "This saved layout was already removed.";
    }

    internal async Task<string> DeleteSavedSessionAsync(Guid id)
    {
        var entry = await Task.Run(() => WorkspaceStorage.Catalog().Find(id));
        if (entry is null) return "This saved session was already removed.";
        bool IsOpen() => heldOpen(id);

        if (life.Ending || IsOpen()) return "Close the session windows before deleting their saved record.";
        if (!await dialogs.ConfirmAsync("Delete saved session?",
            $"Delete “{SessionSummary.DisplayName(entry)}” and its saved layouts? Running terminals stay open.",
            "Delete saved session", ConfirmationKind.Destructive, WorkspaceIcon.Trash)) return "Saved session kept.";
        if (life.Ending || pages.Current != "Sessions" || IsOpen()) return "Saved session kept.";
        return await Task.Run(() => WorkspaceStorage.Catalog().DeleteSavedSession(entry))
            ? "Saved session deleted." : "This saved session changed. Review it again.";
    }
}
