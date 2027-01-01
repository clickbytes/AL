using AL.Workspaces;

namespace AL.Desktop;

internal sealed record ScreenOrigin(Guid Window, WorkspaceScreenLayout Tree);

/// <summary>Keeping the original split tree lets a screen move back to the place it left.</summary>
internal sealed class ScreenOrigins(WindowSnapshotMap snapshots, ScreenNames names, WorkspaceTabs tabs,
    ScreenLayoutState screens)
{
    private readonly Dictionary<Guid, ScreenOrigin> origins = [];

    internal Guid WindowId => snapshots.WindowId;
    internal Guid? SavedId(Guid tab) => snapshots.SavedId(tab);
    internal ScreenOrigin? Find(Guid tab) => origins.GetValueOrDefault(tab);

    internal void Received(Guid tab, ScreenOrigin? origin, Guid from, WorkspaceWindowSnapshot previous)
    {
        if (origin?.Window == WindowId)
        {
            if (snapshots.MapVisible(tabs, origin.Tree) is { } tree) screens.SetLayout(tree);
        }
        else origins[tab] = new(from, previous.VisibleScreens());
    }

    internal void Remove(Guid tab)
    {
        snapshots.Remove(tab);
        origins.Remove(tab);
        names.Remove(tab);
    }
}
