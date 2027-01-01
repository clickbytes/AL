using AL.Workspaces;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    internal int? DefaultBudgetCpu => settings.Current.DefaultLimits.CpuBasisPoints;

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

    internal BudgetTarget[] LiveBudgets() => CaptureBudgets(null);

    private BudgetTarget[] CaptureBudgets(Guid? workspace)
    {
        var result = new List<BudgetTarget>();
        foreach (var group in OpenSessionWindows().Where(w => !w.Phases.IsRestoringLayout && w.tabs.Views.Count > 0 &&
            (workspace is null || w.Workspace.Id == workspace))
            .GroupBy(w => w.Workspace.Id))
        {
            var members = new Dictionary<WorkspaceSessionLink, BudgetMember>();
            var windows = new List<WorkspaceWindowSnapshot>();
            foreach (var window in group)
            {
                if (window.CaptureMainWindow() is not { } snapshot) continue;
                windows.Add(snapshot);
                foreach (var pane in snapshot.Tabs.SelectMany(tab => tab.Root.EnumeratePanes()))
                {
                    if (pane.Session is not { } link) continue;
                    var owner = window.panes.GetValueOrDefault(pane.Id)?.Controller ?? window.controller;
                    if (owner.Generation != link.OwnerGeneration) continue;
                    var info = owner.Current?.Id == link.SessionId ? owner.Current :
                        window.controller.Sessions.SingleOrDefault(session => session.Id == link.SessionId);
                    if (info is null || info.Exited) continue;
                    if (!members.TryGetValue(link, out var existing) || !existing.Writer)
                        members[link] = new(owner, info.Epoch, info.ProcessId, info.CanWrite, info.Shell, info.StartedUtcTicks);
                }
            }
            result.Add(new(group.Key, group.First().Workspace.DisplayName ?? "Session",
                CpuBudgetPlanner.Describe(windows), members, true));
        }
        return result.ToArray();
    }

    internal async Task<CpuBudgetResult> ApplyBudgetAsync(BudgetTarget target, CpuAllocation[] plan, CancellationToken token,
        Action<int>? reportVerified = null)
    {
        var application = new CpuBudgetApplication(controller, id => closing ? null : CaptureBudgets(id).SingleOrDefault());
        var result = await application.ApplyBudgetAsync(target, plan, token, reportVerified);
        if (closing) return result;
        foreach (var window in OpenSessionWindows().Where(w => w.Workspace.Id == target.Id && !w.closing))
            window.ReloadResources();
        return result;
    }
}
