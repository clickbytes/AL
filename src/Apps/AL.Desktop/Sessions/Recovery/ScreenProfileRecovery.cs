using AL.Workspaces;

namespace AL.Desktop;

internal sealed record ScreenRecoveryPlan(IReadOnlyList<WorkspacePaneSnapshot> Panes, int Duplicates, int Unavailable)
{
    internal string SkippedPanes(string action)
    {
        var message = "";
        if (Duplicates > 0) message += $" {action} {Duplicates} duplicate or previously attempted {(Duplicates == 1 ? "pane" : "panes")}.";
        if (Unavailable > 0) message += $" {action} {Unavailable} {(Unavailable == 1 ? "pane" : "panes")} with unavailable profiles.";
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

    internal ScreenRecoveryPlan Plan(WorkspaceLayout layout, Guid generation, IReadOnlyList<string> shells,
        IReadOnlyDictionary<Guid, WorkspacePaneSnapshot> bindings, Func<Guid, bool> attached)
    {
        var panesToStart = new List<WorkspacePaneSnapshot>();
        var seen = new HashSet<WorkspaceSessionLink>();
        var duplicates = 0;
        var unavailable = 0;
        foreach (var pane in layout.Panes)
        {
            if (pane.SessionId is not null || attached(pane.PaneId) ||
                bindings.GetValueOrDefault(pane.PaneId) is not { Session: { } link } saved ||
                generation == Guid.Empty || link.OwnerGeneration == generation) continue;

            if (saved.ConnectionProfileId is not null || saved.ProfileId == "generic" || !shells.Contains(saved.ProfileId)) unavailable++;
            else if (Attempted(generation, link) || !seen.Add(link)) duplicates++;
            else panesToStart.Add(saved);
        }
        return new(panesToStart, duplicates, unavailable);
    }
}
