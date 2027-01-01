using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal static class BudgetReadings
{
    /// <summary>The project of a session, or null when it has none.</summary>
    internal static WorkspaceProject? ReadProject(WorkspaceStores stores, Guid workspace)
    {
        var catalog = stores.Projects().Load();
        return catalog.Membership.TryGetValue(workspace, out var project)
            ? catalog.Projects.FirstOrDefault(entry => entry.Id == project) : null;
    }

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

    /// <summary>The CPU limit and the start of each terminal that could be read.</summary>
    /// <returns>Caps only of the terminals that this window writes. A value of null says that it has none.</returns>
    internal static async Task<(Dictionary<WorkspaceSessionLink, int?> Caps,
        Dictionary<WorkspaceSessionLink, StartedLimits> Started)> ReadAsync(
        BudgetTarget target, Func<bool> current, CancellationToken token)
    {
        var caps = new Dictionary<WorkspaceSessionLink, int?>();
        var started = new Dictionary<WorkspaceSessionLink, StartedLimits>();
        foreach (var (link, member) in target.Members)
        {
            if (!current() || token.IsCancellationRequested) break;
            try
            {
                // A confirmed cap takes input control. What a terminal started with does not.
                var reading = member.Writer
                    ? await member.Owner.BudgetCpuAsync(link.OwnerGeneration, link.SessionId, member.Epoch, null,
                        current, token)
                    : await member.Owner.SampleResourcesAsync(link.SessionId, token);
                started[link] = StartedLimits.Of(reading);
                if (member.Writer) caps[link] = SessionCpuLimit.Confirmed(reading);
            }
            catch (Exception e) when (Unavailable(e))
            {
                // A failed or unauthorized read must never reuse a previous cap.
            }
        }
        return (caps, started);
    }

    /// <summary>
    /// What each of these terminals started with. Reading it takes no input control. One that cannot be asked is
    /// missing.
    /// </summary>
    internal static async Task<Dictionary<WorkspaceSessionLink, StartedLimits>> ReadStartedAsync(
        BudgetTarget target, IEnumerable<WorkspaceSessionLink> terminals, CancellationToken token)
    {
        var started = new Dictionary<WorkspaceSessionLink, StartedLimits>();
        foreach (var link in terminals)
        {
            if (token.IsCancellationRequested || !target.Members.TryGetValue(link, out var member)) continue;
            try { started[link] = StartedLimits.Of(await member.Owner.SampleResourcesAsync(link.SessionId, token)); }
            catch (Exception e) when (Unavailable(e)) { }
        }
        return started;
    }

    private static bool Unavailable(Exception error) => error is IOException or InvalidOperationException
        or UnauthorizedAccessException or OperationCanceledException or TimeoutException or InvalidDataException;
}
