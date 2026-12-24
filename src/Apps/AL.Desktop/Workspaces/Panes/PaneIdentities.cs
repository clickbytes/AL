using AL.Workspaces;

namespace AL.Desktop;

/// <summary>What belongs to the panes of one window and goes with a pane when it moves.</summary>
internal sealed class PaneIdentities
{
    internal Dictionary<Guid, string> Names { get; } = [];

    /// <summary>Text sizes of panes without a view of their own. A view holds its size itself.</summary>
    internal Dictionary<Guid, int> FontSizes { get; } = [];

    /// <summary>What a restored or moved pane keeps of its saved layout.</summary>
    internal Dictionary<Guid, WorkspacePaneSnapshot> Saved { get; } = [];

    /// <summary>By session: a connection describes the process, which two panes can show.</summary>
    internal Dictionary<Guid, ConnectionProfile> Connections { get; } = [];

    /// <summary>A moved pane has a new ID, often in another window. The caller removes the source pane.</summary>
    internal void Copy(Guid pane, Guid session, PaneIdentities target, Guid destination, int? fontSize)
    {
        if (Names.TryGetValue(pane, out var name)) target.Names[destination] = name;
        if (fontSize is int size) target.FontSizes[destination] = size;
        else target.FontSizes.Remove(destination);
        if (Saved.TryGetValue(pane, out var saved)) target.Saved[destination] = saved with { Id = destination };
        ShareConnection(session, target);
    }

    internal void ShareConnection(Guid session, PaneIdentities target)
    {
        if (Connections.TryGetValue(session, out var connection)) target.Connections[session] = connection;
    }

    internal void Forget(Guid pane)
    {
        Names.Remove(pane);
        Saved.Remove(pane);
    }
}
