using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>A hidden pane can outlive a session that the host no longer lists.</summary>
internal sealed class MissingTerminals
{
    internal sealed record End(Guid Screen, Guid Pane, SessionInfo Session, Guid Generation);

    private readonly Dictionary<Guid, (SessionInfo Session, Guid Generation)> listed = new();
    private readonly HashSet<(Guid Pane, Guid Session)> seen = [];

    // A visible pane reports its end directly, before or after a refresh of the list.
    internal void Reported(Guid pane, Guid session) => seen.Add((pane, session));

    internal IEnumerable<End> Observe(IOpenWindow window, PanesClosing closing, IReadOnlyList<SessionInfo> entries,
        Guid generation)
    {
        foreach (var session in entries) listed[session.Id] = (session, generation);
        // Remember the list during a restore or import, but wait for the refresh after the panes are bound.
        if (!window.Phases.MayDropGoneTerminals) yield break;
        var live = entries.Select(session => session.Id).ToHashSet();
        foreach (var screen in window.Screens.Views)
        {
            if (!window.Panes.Layouts.TryGetValue(screen.ViewId, out var layout)) continue;
            foreach (var leaf in layout.Panes)
            {
                var pane = leaf.PaneId;
                if (leaf.SessionId is not Guid session || live.Contains(session) ||
                    !listed.TryGetValue(session, out var was) ||
                    window.Panes.Views.GetValueOrDefault(pane)?.Controller.Current is not null ||
                    !closing.Finished(pane).IsCompleted || !seen.Add((pane, session))) continue;
                yield return new(screen.ViewId, pane, was.Session, was.Generation);
            }
        }
    }
}
