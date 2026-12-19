using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed class WindowNavigationState
{
    private IReadOnlyList<SessionInfo>? inventory;
    private bool hadConnection;
    internal WorkspaceTabs Tabs { get; } = new();
    internal Guid? RestoredScreen { get; set; }
    internal long Revision { get; private set; }
    internal Guid? Selected { get; private set; }

    internal void ViewChanged() => Revision++;

    internal void Invalidate() => inventory = null;

    internal bool Update(IReadOnlyList<SessionInfo> sessions, Guid? current, bool connected, out bool selectionChanged)
    {
        selectionChanged = Selected != current;
        if (!selectionChanged && hadConnection == connected && ReferenceEquals(inventory, sessions)) return false;
        hadConnection = connected;
        inventory = sessions;
        Selected = current;
        if (selectionChanged) ViewChanged();
        return true;
    }

    // Reconcile host terminals and screen IDs before the window redraws anything.
    // Losing the primary terminal cannot discard other panes on the same screen.
    internal bool Synchronize(IReadOnlyList<SessionInfo> sessions, bool connected,
        IDictionary<Guid, WorkspaceLayout> layouts, Guid? displayed)
    {
        if (!connected) return false;
        bool layoutChanged = false;
        var available = sessions.Select(session => session.Id).ToHashSet();
        foreach (var existing in Tabs.Views.ToArray())
        {
            if (existing.IsRestored || available.Contains(existing.SessionId) ||
                !layouts.TryGetValue(existing.ViewId, out var layout) ||
                !layout.TryClose(existing.ViewId, out var remaining)) continue;
            layouts[existing.ViewId] = remaining;
            Tabs.KeepLayoutWithoutPrimary(existing.ViewId);
            if (displayed == existing.ViewId) RestoredScreen = existing.ViewId;
            layoutChanged = true;
        }
        Tabs.Sync(sessions, Selected);
        return layoutChanged;
    }
}
