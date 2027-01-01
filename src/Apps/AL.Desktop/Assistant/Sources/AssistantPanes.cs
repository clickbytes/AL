using AL.Memory;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Observe only live panes. A missing source never creates or reconnects a session.</summary>
internal sealed class AssistantPanes(IOpenWindow window, AgentSessionProfiles profiles, AgentStates states)
{
    internal IEnumerable<PaneObservation> Capture()
    {
        if (window.Phases.IsClosing || window.Phases.IsRestoringLayout) yield break;
        foreach (var (screen, layout) in window.Panes.Layouts)
        foreach (var leaf in layout.Panes)
        {
            var owner = window.Panes.Views.GetValueOrDefault(leaf.PaneId)?.Controller;
            var controller = owner ?? window.Host;
            if (!controller.Connected || Resolve(leaf.SessionId, owner?.Current, window.Host.Sessions) is not { } session) continue;
            yield return new(window.Workspace.Id, screen, leaf.PaneId, controller.Generation, session,
                profiles.Find(session.Id), states.Find(session.Id));
        }
    }

    // A view can still point to the previous session during a switch. Do not attribute its output to this pane.
    internal static SessionInfo? Resolve(Guid? expected, SessionInfo? shown,
        IReadOnlyList<SessionInfo> sessions)
    {
        if (expected is null) return null;
        var candidate = shown ?? sessions.FirstOrDefault(session => session.Id == expected);
        return candidate is { Exited: false } && candidate.Id == expected ? candidate : null;
    }

    internal PaneObservation? Find(ActivityItem item, IReadOnlyDictionary<Guid, Guid> membership) =>
        Capture().FirstOrDefault(pane => AssistantEvidence.Matches(item, pane, membership)
            && window.Screens.FindView(pane.Screen) is not null);
}
