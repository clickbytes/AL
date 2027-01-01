using System.Data.Common;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed record BudgetMember(SessionController Owner, long Epoch, int Pid, bool Writer, string Shell, long StartedUtcTicks);
internal sealed record BudgetTarget(Guid Id, string Name, BudgetScreen[] Screens,
    Dictionary<WorkspaceSessionLink, BudgetMember> Members, bool Live, DateTimeOffset? SavedAt = null)
{
    internal bool SameLayout(BudgetTarget? live) => live is { Live: true } && live.Id == Id &&
        live.Screens.Length == Screens.Length && live.Screens.All(s => Screens.Any(old =>
            old.Id == s.Id && old.Missing == s.Missing && old.Terminals.SequenceEqual(s.Terminals)));
}

/// <summary>What a budget did, and how serious that is.</summary>
internal sealed record CpuBudgetResult(string Message, NoticeSeverity Severity);

internal sealed class CpuBudgetApplication(SessionController controller, Func<Guid, BudgetTarget?> capture)
{
    internal async Task<CpuBudgetResult> ApplyBudgetAsync(BudgetTarget target, CpuAllocation[] plan,
        CancellationToken token, Action<int>? reportVerified = null)
    {
        var generation = controller.Generation;
        var hostPid = controller.OwnerProcessId;
        var stopped = new CpuBudgetResult($"Stopped. Verified 0 of {plan.Length}. Refresh and select live terminals.",
            NoticeSeverity.Warning);
        if (plan.Length == 0 || !target.Live || plan.Any(item => !target.Members.ContainsKey(item.Terminal)))
            return stopped;
        // Read from the host now: what a terminal started with decides what a budget may do to its limit.
        var started = await BudgetReadings.ReadStartedAsync(target, plan.Select(item => item.Terminal), token);
        // One that this window may write and cannot ask could be an agent terminal that would lose its limit.
        if (plan.Any(item => target.Members[item.Terminal].Writer && !started.ContainsKey(item.Terminal)))
            return stopped;
        var changes = plan.Select(item =>
        {
            var member = target.Members[item.Terminal];
            return new CpuBudgetChange(item, hostPid, member.Pid, member.StartedUtcTicks,
                started.GetValueOrDefault(item.Terminal));
        }).ToArray();
        // A terminal that keeps its own limit is not written, so this window need not control it.
        var written = changes.Where(change => !change.Keeps).Select(change => change.Allocation).ToArray();
        return await ApplyChangesAsync(changes, () => Current(), Request, reportVerified);

        bool Current(CpuAllocation? restoring = null)
        {
            if (token.IsCancellationRequested || !target.Live || generation == Guid.Empty || hostPid <= 0 ||
                controller.Generation != generation || controller.OwnerProcessId != hostPid) return false;
            var live = capture(target.Id);
            if (live is null || !target.SameLayout(live)) return false;
            // Another member may have lost its writer. Only compensate members whose own lease still matches.
            return restoring is null ? written.All(Matches) : Matches(restoring);

            bool Matches(CpuAllocation item) =>
                item.Terminal.OwnerGeneration == generation &&
                live.Members.TryGetValue(item.Terminal, out var member) && member.Writer &&
                member.Owner.Generation == generation && member.Owner.OwnerProcessId == hostPid &&
                target.Members.GetValueOrDefault(item.Terminal) == member;
        }

        Task<TerminalResourceSnapshot> Request(CpuBudgetChange change, CpuWrite? limit, bool restoring)
        {
            var item = change.Allocation;
            var member = target.Members[item.Terminal];
            return member.Owner.BudgetCpuAsync(generation, item.Terminal.SessionId, member.Epoch, limit,
                () => Current(restoring ? item : null), token, change);
        }
    }

    internal static async Task<CpuBudgetResult> ApplyChangesAsync(CpuBudgetChange[] planned, Func<bool> current,
        Func<CpuBudgetChange, CpuWrite?, bool, Task<TerminalResourceSnapshot>> request,
        Action<int>? reportVerified = null)
    {
        // A terminal that keeps its own limit is neither read nor written.
        var changes = planned.Where(change => !change.Keeps).ToArray();
        var kept = OwnLimits.Kept(planned.Length - changes.Length);
        if (kept.Length > 0) kept = $" {kept}.";
        if (changes.Length == 0) return new($"Nothing to change.{kept}", NoticeSeverity.Information);
        var applied = new Stack<CpuBudgetChange>();
        int verified = 0;
        try
        {
            if (!current()) throw new InvalidOperationException("Refresh. The layout or control of a terminal has changed.");
            foreach (var change in changes)
                await request(change, null, false);

            // Lower limits before raising others. Compensation reverses that order.
            foreach (var change in changes.OrderBy(c => Cost(c.Wanted) - Cost(c.Previous)))
            {
                if (!current()) throw new InvalidOperationException("Layout or terminal control changed.");
                await request(change, new CpuWrite(change.Wanted), false);
                if (change.Previous != change.Wanted) applied.Push(change);
                verified++;
                reportVerified?.Invoke(verified);
            }
            if (!current()) throw new InvalidOperationException("Layout changed. Review the limits.");
            return new($"Verified {verified} CPU limits on the host.{kept} Reapply after layout or ownership changes.",
                NoticeSeverity.Success);
        }
        catch (Exception failure) when (Expected(failure))
        {
            var restored = 0;
            var unknown = changes.Any(change => change.Unconfirmed);
            var review = changes.Where(change => change.Unconfirmed).ToHashSet();
            // Do not increase any earlier limits while a later operation has an ambiguous outcome.
            foreach (var change in applied)
            {
                if (unknown)
                {
                    review.Add(change);
                    continue;
                }
                try
                {
                    await request(change, new CpuWrite(change.Previous), true);
                    restored++;
                }
                catch (Exception rollback) when (Expected(rollback))
                {
                    unknown = change.Unconfirmed;
                    review.Add(change);
                }
            }
            var detail = unknown ? " A write outcome is unknown." : "";
            if (applied.Count > 0) detail += $" Restored {restored} of {applied.Count} changed limits.";
            if (review.Count > 0)
            {
                var ids = review.Select(change => change.ProcessId).Order().Take(5);
                var more = review.Count > 5 ? $" +{review.Count - 5}" : "";
                detail += $" Partial changes may remain. Review PID {string.Join(", ", ids)}{more}.";
            }
            return new($"Stopped. Verified {verified} of {changes.Length}.{detail} Check live limits before retrying. {Reason(failure)}",
                NoticeSeverity.Warning);
        }
    }

    // No limit counts as the highest one, so removing a limit comes after every lowering.
    private static long Cost(int? basisPoints) => basisPoints ?? int.MaxValue;

    private static string Reason(Exception failure) => failure is SessionProtocolException refusal
        ? SessionFailure.DescribeProtocol(refusal.Code) : failure.Message;

    private static bool Expected(Exception e) => e is DbException or IOException or InvalidDataException or
        UnauthorizedAccessException or InvalidOperationException or OperationCanceledException or TimeoutException;
}
