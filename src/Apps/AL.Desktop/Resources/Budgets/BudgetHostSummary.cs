using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed class BudgetHostSummary(SessionHostInventory inventory)
{
    private readonly HashSet<Guid> sessions = inventory.Sessions.Where(s => !s.Exited).Select(s => s.Id).ToHashSet();

    internal bool IsCurrent(SessionController controller) => inventory.IsCurrent(controller);

    internal bool IsReachable(WorkspaceSessionLink link) =>
        link.OwnerGeneration == inventory.Generation && sessions.Contains(link.SessionId);

    internal string Describe(BudgetTarget target)
    {
        var links = target.Screens.SelectMany(s => s.Terminals).Distinct().ToArray();
        int previous = links.Count(link => link.OwnerGeneration != inventory.Generation);
        int missing = links.Length - previous - links.Count(IsReachable) + target.Screens.Sum(s => s.Missing);
        string host = $"Session host PID {inventory.ProcessId}";
        if (!target.Live)
            return $"{host} · {links.Count(IsReachable)} reachable · {previous} from a previous host · {missing} unavailable";

        int writers = target.Members.Values.Count(member => member.Writer);
        int observers = target.Members.Count - writers;
        int unverified = links.Count(IsReachable) - target.Members.Count;
        var summary = $"{host} · {writers} {(writers == 1 ? "writer" : "writers")} · " +
            $"{observers} {(observers == 1 ? "observer" : "observers")} · {missing} unavailable · {previous} from a previous host";
        return unverified > 0 ? $"{summary} · {unverified} without a verified role" : summary;
    }

    internal string DescribeLink(WorkspaceSessionLink link) =>
        link.OwnerGeneration != inventory.Generation ? "Previous host" :
        IsReachable(link) ? "Reachable on this host" : "Unavailable";
}
