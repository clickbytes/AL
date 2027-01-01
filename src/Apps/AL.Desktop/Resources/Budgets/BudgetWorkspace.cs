using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Collects the live budget membership across windows. Rechecks it before writing to any terminal.</summary>
internal sealed class BudgetWorkspace
{
    private readonly IOpenWindows windows;
    private readonly IWindowLife life;
    private readonly SettingsPresenter settings;
    private readonly Func<WorkspaceWindowSnapshot?> snapshot;
    private readonly Action reload;

    internal BudgetWorkspace(IOpenWindows windows, IWindowLife life, SettingsPresenter settings, WorkspaceStores stores,
        Func<WorkspaceWindowSnapshot?> snapshot, Action reload, INotices notices)
    {
        this.windows = windows;
        this.life = life;
        this.settings = settings;
        this.snapshot = snapshot;
        this.reload = reload;
        Stores = stores;
        Inherited = new(life, notices, Current, ReadAsync, () => DefaultBudgetCpu,
            (target, plan) => ApplyBudgetAsync(target, plan, CancellationToken.None), reload);
    }

    internal WorkspaceStores Stores { get; }
    internal SessionController Controller => windows.Own.Host;
    internal Guid Id => windows.Own.Workspace.Id;
    internal int? DefaultBudgetCpu => settings.Current.DefaultLimits.CpuBasisPoints;
    internal InheritedCpuPolicy Inherited { get; }

    internal Task ReconcileAsync()
    {
        // Snapshot autosave coalesces split, move and restore operations. One window reconciles each workspace.
        var lead = windows.All.FirstOrDefault(w => !w.Phases.IsClosing && w.Workspace.Id == Id);
        return lead?.Parts.Terminals.Budgets.Inherited.CheckAsync() ?? Task.CompletedTask;
    }

    internal Task<WorkspaceBudget> ReadPolicyAsync(Guid workspace) =>
        Task.Run(() => Stores.Budgets().Load().GetValueOrDefault(workspace) ?? WorkspaceBudget.Empty);

    internal async Task<CpuPolicy> ReadAsync(Guid workspace)
    {
        var policy = await ReadPolicyAsync(workspace);
        var project = await Task.Run(() => BudgetReadings.ReadProject(Stores, workspace));
        return new(policy, project?.DefaultCpuBasisPoints);
    }

    internal BudgetTarget? Current() => CaptureBudgets(Id).SingleOrDefault();

    internal Task RequireAsync(WorkspaceSessionLink terminal, int? basisPoints, Func<bool> stillTarget) =>
        LiveCpuBudget.RequireAsync(terminal, basisPoints, () => !life.Ending && stillTarget(),
            () => ReadPolicyAsync(Id), () => Current()?.Screens, DefaultBudgetCpu);

    internal BudgetTarget[] LiveBudgets() => CaptureBudgets(null);

    private BudgetTarget[] CaptureBudgets(Guid? workspace)
    {
        var result = new List<BudgetTarget>();
        foreach (var group in windows.All.Where(w => !w.Phases.IsRestoringLayout && w.Screens.Views.Count > 0 &&
            (workspace is null || w.Workspace.Id == workspace))
            .GroupBy(w => w.Workspace.Id))
        {
            var members = new Dictionary<WorkspaceSessionLink, BudgetMember>();
            var snapshots = new List<WorkspaceWindowSnapshot>();
            foreach (var window in group)
            {
                if (window.Parts.Terminals.Budgets.snapshot() is not { } snapshot) continue;
                snapshots.Add(snapshot);
                foreach (var pane in snapshot.Tabs.SelectMany(tab => tab.Root.EnumeratePanes()))
                {
                    if (pane.Session is not { } link) continue;
                    var owner = window.Panes.Views.GetValueOrDefault(pane.Id)?.Controller ?? window.Host;
                    if (owner.Generation != link.OwnerGeneration) continue;
                    var info = owner.Current?.Id == link.SessionId ? owner.Current :
                        window.Host.Sessions.SingleOrDefault(session => session.Id == link.SessionId);
                    if (info is null || info.Exited) continue;
                    if (!members.TryGetValue(link, out var existing) || !existing.Writer)
                        members[link] = new(owner, info.Epoch, info.ProcessId, info.CanWrite, info.Shell, info.StartedUtcTicks);
                }
            }
            result.Add(new(group.Key, group.First().Workspace.DisplayName ?? "Session",
                CpuBudgetPlanner.Describe(snapshots), members, true));
        }
        return result.ToArray();
    }

    internal async Task<CpuBudgetResult> ApplyBudgetAsync(BudgetTarget target, CpuAllocation[] plan, CancellationToken token,
        Action<int>? reportVerified = null)
    {
        var application = new CpuBudgetApplication(Controller, id => life.Ending ? null : CaptureBudgets(id).SingleOrDefault());
        var result = await application.ApplyBudgetAsync(target, plan, token, reportVerified);
        if (life.Ending) return result;
        foreach (var window in windows.All.Where(w => w.Workspace.Id == target.Id && !w.Phases.IsClosing))
            window.Parts.Terminals.Budgets.reload();
        return result;
    }
}
