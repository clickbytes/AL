using System.Data.Common;
using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed record BudgetMember(SessionController Owner, long Epoch, int Pid, bool Writer, string Shell);
internal sealed record BudgetTarget(Guid Id, string Name, BudgetScreen[] Screens,
    Dictionary<WorkspaceSessionLink, BudgetMember> Members, bool Live, DateTimeOffset? SavedAt = null);

// A budget operation is bound to the initiating host. Re-read just the selected
// workspace before every request, including the host's pre-write callback.
internal sealed class CpuBudgetApplication(SessionController controller, Func<Guid, BudgetTarget?> capture)
{
    internal async Task<string> ApplyBudgetAsync(BudgetTarget target, CpuAllocation[] plan, CancellationToken token)
    {
        var generation = controller.Generation;
        var hostPid = controller.OwnerProcessId;
        bool Current()
        {
            if (token.IsCancellationRequested || !target.Live || generation == Guid.Empty || hostPid <= 0 ||
                controller.Generation != generation || controller.OwnerProcessId != hostPid) return false;
            var live = capture(target.Id);
            return live is not null && live.Screens.Length == target.Screens.Length &&
                live.Screens.All(s => target.Screens.Any(old => old.Id == s.Id && old.Missing == s.Missing &&
                    old.Terminals.SequenceEqual(s.Terminals))) &&
                plan.All(a => a.Terminal.OwnerGeneration == generation &&
                    live.Members.TryGetValue(a.Terminal, out var m) && m.Writer && m.Owner.OwnerProcessId == hostPid &&
                    target.Members.GetValueOrDefault(a.Terminal) == m);
        }
        var completed = 0;
        try
        {
            if (!Current()) throw new InvalidOperationException("Refresh. The layout or writer has changed.");
            var pending = new List<(CpuAllocation Limit, int Previous)>();
            foreach (var limit in plan)
            {
                var before = await Request(limit, null);
                if (before.LocalCpuBasisPoints is not { State: ResourceReadingState.Known, Value: int previous })
                    throw new InvalidOperationException("Cannot verify the current limit.");
                pending.Add((limit, previous));
            }
            // Lower limits before raising others. The host checks membership and epoch on every request.
            foreach (var (limit, previous) in pending.OrderBy(p => p.Limit.BasisPoints - p.Previous))
            {
                var applied = await Request(limit, limit.BasisPoints);
                if (applied.LocalCpuBasisPoints is not { State: ResourceReadingState.Known, Value: int actual }
                    || actual != limit.BasisPoints)
                    throw new InvalidOperationException("Host did not confirm the requested cap.");
                completed++;
            }
            if (!Current()) throw new InvalidOperationException("Layout changed. Review the limits.");
            return $"Verified {completed} CPU limits on the host. Reapply after layout or ownership changes.";
        }
        catch (Exception e) when (e is DbException or IOException or InvalidDataException or
            UnauthorizedAccessException or InvalidOperationException or OperationCanceledException or TimeoutException)
        {
            return $"Stopped. Verified {completed} of {plan.Length}. Check live limits before retrying. {e.Message}";
        }

        Task<TerminalResourceSnapshot> Request(CpuAllocation item, int? limit)
        {
            var member = target.Members[item.Terminal];
            return member.Owner.BudgetCpuAsync(item.Terminal.OwnerGeneration, item.Terminal.SessionId,
                member.Epoch, limit, Current, token);
        }
    }
}
