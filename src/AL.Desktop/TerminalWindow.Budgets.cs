using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed record BudgetMember(SessionController Owner, long Epoch, int Pid, bool Writer, string Shell);
internal sealed record BudgetTarget(Guid Id, string Name, BudgetScreen[] Screens,
    Dictionary<WorkspaceSessionLink, BudgetMember> Members, bool Live, DateTimeOffset? SavedAt = null);

internal sealed partial class TerminalWindow
{
    private BudgetWindow? budgetWindow;

    internal Task OpenBudgetsAsync()
    {
        if (closing) return Task.CompletedTask;
        if (budgetWindow is null)
        {
            budgetWindow = new BudgetWindow(this, Surface, ThemeBackground, Text, Muted, Accent, ThemeBorder);
            budgetWindow.Closed += (_, _) => budgetWindow = null;
            budgetWindow.Show(this);
        }
        else
        {
            if (budgetWindow.WindowState == WindowState.Minimized) budgetWindow.WindowState = WindowState.Normal;
            budgetWindow.Activate();
            return budgetWindow.ShowSessionAsync(Workspace.Id);
        }
        return Task.CompletedTask;
    }

    internal BudgetTarget[] LiveBudgets()
    {
        var result = new List<BudgetTarget>();
        foreach (var group in OpenSessionWindows().Where(w => !w.restoringMainSnapshot && w.tabs.Views.Count > 0)
            .GroupBy(w => w.Workspace.Id))
        {
            var members = new Dictionary<WorkspaceSessionLink, BudgetMember>();
            var windows = new List<WorkspaceWindowSnapshot>();
            foreach (var window in group)
            {
                if (window.CaptureMainWindow() is not { } snapshot) continue;
                windows.Add(snapshot);
                foreach (var pane in snapshot.Tabs.SelectMany(tab => PaneWorkspaceSnapshotMapper.EnumeratePanes(tab.Root)))
                {
                    if (pane.Session is not { } link) continue;
                    var owner = window.panes.GetValueOrDefault(pane.Id)?.Controller ?? window.controller;
                    if (owner.Generation != link.OwnerGeneration) continue;
                    var info = owner.Current?.Id == link.SessionId ? owner.Current :
                        owner.Sessions.SingleOrDefault(session => session.Id == link.SessionId);
                    if (info is null || info.Exited) continue;
                    if (!members.TryGetValue(link, out var existing) || !existing.Writer)
                        members[link] = new(owner, info.Epoch, info.ProcessId, info.CanWrite, info.Shell);
                }
            }
            result.Add(new(group.Key, group.First().Workspace.DisplayName ?? "Session",
                CpuBudgetPlanner.Describe(windows), members, true));
        }
        return result.ToArray();
    }

    internal async Task<string> ApplyBudgetAsync(BudgetTarget target, CpuAllocation[] plan, CancellationToken token)
    {
        var generation = controller.Generation;
        var hostPid = controller.OwnerProcessId;
        bool Current()
        {
            if (closing || token.IsCancellationRequested || !target.Live || generation == Guid.Empty || hostPid <= 0 ||
                controller.Generation != generation || controller.OwnerProcessId != hostPid) return false;
            var live = LiveBudgets().SingleOrDefault(t => t.Id == target.Id);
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
        catch (Exception e) when (IsMainSnapshotFailure(e) || e is OperationCanceledException or TimeoutException)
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
