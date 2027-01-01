using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Check identities and capacity before adding a staged screen to a window.</summary>
internal sealed class RestoredScreens(WindowPaneState state, WorkspaceTabs tabs, PaneIdentities identities,
    ScreenNames screenNames, WindowSnapshotMap snapshotMap, IWindowLife life, Action refresh)
{
    internal const int Limit = 24;

    internal void Resume(Guid id)
    {
        if (id == Guid.Empty) throw new InvalidDataException("Invalid saved window ID.");
        snapshotMap.WindowId = id;
    }

    internal void Check(PendingRestoredScreen screen)
    {
        if (life.Ending) throw new InvalidOperationException("The destination window is closing.");
        if (tabs.Views.Count >= Limit) throw new InvalidDataException("The destination has reached its screen limit.");
        if (screen.SavedId is Guid saved)
        {
            var existing = state.Layouts.Values.SelectMany(layout => NodeIds(layout.Root))
                .Concat(snapshotMap.SavedIds(tabs))
                .Append(snapshotMap.WindowId).ToHashSet();
            if (!existing.Add(saved) || NodeIds(screen.Layout.Root).Any(id => !existing.Add(id)))
                throw new InvalidDataException("The destination already has one of these session IDs.");
        }
        if (screen.Panes.Keys.Any(id => state.Views.ContainsKey(id) || identities.Saved.ContainsKey(id)))
            throw new InvalidDataException("The destination already has one of these panes.");
    }

    internal void Install(PendingRestoredScreen screen)
    {
        Check(screen);
        state.Layouts.Add(screen.ViewId, screen.Layout);
        tabs.Add(screen.ViewId);
        if (screen.DisplayName is { } name) screenNames.Set(screen.ViewId, name);
        if (screen.SavedId is Guid id) snapshotMap.Add(screen.ViewId, id);
        snapshotMap.SetMarkerId(screen.ViewId, screen.MarkerId);
        foreach (var (paneId, pending) in screen.Panes)
        {
            identities.Saved.Add(paneId, pending.Binding);
            if (pending.Binding.DisplayName is { } label) identities.Names[paneId] = label;
            else identities.Names.Remove(paneId);
            state.Views.Add(paneId, pending.View);
            pending.View.StateChanged += refresh;
        }
    }

    private static IEnumerable<Guid> NodeIds(WorkspaceNode node) => node is WorkspaceSplit branch
        ? NodeIds(branch.First).Concat(NodeIds(branch.Second)).Prepend(branch.Id) : [node.Id];
}
