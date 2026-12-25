using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Why a saved pane cannot start together with the others.</summary>
internal enum StartBlocker { None, Agent, Ssh, Unavailable }

internal sealed record ScreenRecoveryPlan(IReadOnlyList<WorkspacePaneSnapshot> Panes, int Duplicates, int Unavailable,
    int Agents = 0)
{
    internal string SkippedPanes(string action)
    {
        var message = "";
        if (Duplicates > 0) message += $" {action} {Duplicates} duplicate or previously attempted {(Duplicates == 1 ? "pane" : "panes")}.";
        if (Unavailable > 0) message += $" {action} {Unavailable} {(Unavailable == 1 ? "pane" : "panes")} with unavailable profiles.";
        if (Agents > 0) message += $" {action} {Agents} agent {(Agents == 1 ? "pane" : "panes")}. Agents are started one by one from the pane menu.";
        return message;
    }
}

// Retain attempts per destination generation. A repeated bulk restore must not
// spawn more processes for a terminal shared by multiple panes.
internal sealed class ScreenProfileRecovery
{
    private readonly HashSet<(Guid Destination, WorkspaceSessionLink Source)> attempts = [];
    internal bool Attempted(Guid destination, WorkspaceSessionLink source) => attempts.Contains((destination, source));
    internal void RecordAttempt(Guid destination, WorkspaceSessionLink source) => attempts.Add((destination, source));

    internal static StartBlocker Blocker(WorkspacePaneSnapshot saved, IReadOnlyList<string> shells) =>
        saved is { ProfileId: "generic", AgentProfileId: not null } ? StartBlocker.Agent :
        saved.ConnectionProfileId is not null || saved.ProfileId == "ssh" ? StartBlocker.Ssh :
        saved.ProfileId == "generic" || !shells.Contains(saved.ProfileId) ? StartBlocker.Unavailable : StartBlocker.None;

    /// <param name="running">The terminals that the host of this generation still runs.</param>
    internal ScreenRecoveryPlan Plan(WorkspaceLayout layout, Guid generation, IReadOnlySet<Guid> running,
        IReadOnlyList<string> shells,
        IReadOnlyDictionary<Guid, WorkspacePaneSnapshot> bindings, Func<Guid, bool> attached)
    {
        var panesToStart = new List<WorkspacePaneSnapshot>();
        var seen = new HashSet<WorkspaceSessionLink>();
        var duplicates = 0;
        var unavailable = 0;
        var agents = 0;
        foreach (var pane in layout.Panes)
        {
            if (pane.SessionId is not null || attached(pane.PaneId) ||
                bindings.GetValueOrDefault(pane.PaneId) is not { Session: { } link } saved ||
                generation == Guid.Empty || link.OwnerGeneration == generation && running.Contains(link.SessionId)) continue;

            var blocker = Blocker(saved, shells);
            if (blocker == StartBlocker.Agent) agents++;
            else if (blocker != StartBlocker.None) unavailable++;
            else if (Attempted(generation, link) || !seen.Add(link)) duplicates++;
            else panesToStart.Add(saved);
        }
        return new(panesToStart, duplicates, unavailable, agents);
    }
}
