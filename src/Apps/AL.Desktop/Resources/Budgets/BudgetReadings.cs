using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal static class BudgetReadings
{
    internal static async Task<(BudgetHostSummary? Host, BudgetTarget Target)> ReadHostAsync(
        SessionController source, BudgetTarget target, CancellationToken token)
    {
        var owners = target.Members.Values.Select(member => member.Owner).Append(source).Distinct();
        var inventory = (await Task.WhenAll(owners.Select(ReadAsync))).ToDictionary(item => item.Owner, item => item.Inventory);
        token.ThrowIfCancellationRequested();
        if (inventory[source] is not { } current || !current.IsCurrent(source))
            return (null, target with { Members = [] });

        var host = new BudgetHostSummary(current);
        var members = new Dictionary<WorkspaceSessionLink, BudgetMember>();
        foreach (var (link, member) in target.Members)
        {
            if (!host.IsReachable(link) || inventory[member.Owner] is not { } observed ||
                !observed.IsCurrent(member.Owner) || observed.Generation != current.Generation ||
                observed.ProcessId != current.ProcessId ||
                observed.Sessions.SingleOrDefault(session => session.Id == link.SessionId) is not { Exited: false } session)
                continue;
            // The inventory reports a writer lease but does not list observer attachments.
            if (!session.CanWrite && (member.Owner.Current is not { Exited: false } attached || attached.Id != session.Id))
                continue;
            members[link] = new(member.Owner, session.Epoch, session.ProcessId, session.CanWrite, session.Shell, session.StartedUtcTicks);
        }
        return (host, target with { Members = members });

        async Task<(SessionController Owner, SessionHostInventory? Inventory)> ReadAsync(SessionController owner)
        {
            try { return (owner, await owner.ReadSessionHostInventoryAsync(token)); }
            catch (Exception e) when (Unavailable(e)) { return (owner, null); }
        }
    }

    /// <summary>The CPU limit of each terminal that could be read. A value of null says that it has none.</summary>
    internal static async Task<Dictionary<WorkspaceSessionLink, int?>> ReadAsync(
        BudgetTarget target, Func<bool> current, CancellationToken token)
    {
        var caps = new Dictionary<WorkspaceSessionLink, int?>();
        foreach (var (link, member) in target.Members)
        {
            if (!current() || token.IsCancellationRequested) break;
            if (!member.Writer) continue;
            try
            {
                var reading = await member.Owner.BudgetCpuAsync(link.OwnerGeneration, link.SessionId,
                    member.Epoch, null, current, token);
                caps[link] = SessionCpuLimit.Confirmed(reading);
            }
            catch (Exception e) when (Unavailable(e))
            {
                // A failed or unauthorized read must never reuse a previous cap.
            }
        }
        return caps;
    }

    private static bool Unavailable(Exception error) => error is IOException or InvalidOperationException
        or UnauthorizedAccessException or OperationCanceledException or TimeoutException or InvalidDataException;
}
