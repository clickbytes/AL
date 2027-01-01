using AL.Desktop;
using AL.Workspaces;

internal static class InheritedCpuPolicyChecks
{
    internal static async Task RunAsync()
    {
        var life = new StandInLife();
        var notices = new StandInNotices();
        var a = new WorkspaceSessionLink(Guid.NewGuid(), Guid.NewGuid());
        var b = new WorkspaceSessionLink(a.OwnerGeneration, Guid.NewGuid());
        var screen = new BudgetScreen(Guid.NewGuid(), "First", [a], 0);
        var other = new BudgetScreen(Guid.NewGuid(), "Second", [b], 0);
        var target = new BudgetTarget(Guid.NewGuid(), "Session", [screen, other], [], true);
        var inherited = new CpuPolicy(WorkspaceBudget.Empty, null);
        Check(inherited.Changes(target.Screens, 300, false).Length == 0, "no policy leaves live limits alone");
        var explicitPolicy = inherited with
        {
            Policy = WorkspaceBudget.Empty with { Terminals = new Dictionary<WorkspaceSessionLink, int> { [a] = 90 } }
        };
        Check(explicitPolicy.Changes(target.Screens, 300, false) is [{ BasisPoints: 90 } item] && item.Terminal == a,
            "only explicitly scoped terminals are changed");
        var project = explicitPolicy with { ProjectCpu = 400 };
        var plan = project.Changes(target.Screens, 300, false);
        Check(plan.Single(p => p.Terminal == a).BasisPoints == 90 && plan.Single(p => p.Terminal == b).BasisPoints == 400,
            "terminal overrides the project, project overrides settings");

        BudgetTarget? live = null;
        var captures = 0;
        var reads = 0;
        var writes = new List<CpuAllocation[]>();
        var delayed = new TaskCompletionSource<CpuPolicy>(TaskCreationOptions.RunContinuationsAsynchronously);
        var policy = new InheritedCpuPolicy(life, notices, () => { captures++; return live; },
            _ => ++reads == 1 ? delayed.Task : Task.FromResult(inherited), () => 300,
            (_, allocations) =>
            {
                writes.Add(allocations);
                return Task.FromResult(new CpuBudgetResult("applied", NoticeSeverity.Information));
            }, () => { });
        policy.Refresh();
        Check(captures == 1 && reads == 0 && writes.Count == 0, "no retry while a workspace has no live layout");
        live = target;
        var pending = policy.CheckAsync();
        policy.Refresh();
        await policy.CheckAsync();
        Check(reads == 1, "overlapping refreshes wait for the in-flight read");
        delayed.SetResult(project);
        await pending;
        Check(reads == 2 && writes.Count == 1 && writes[0].Length == 2 &&
            writes[0].All(a => a.BasisPoints == 300), "a newer refresh wins and clears the project default");
        live = target with { Screens = [other, screen] };
        await policy.CheckAsync();
        Check(reads == 2, "reordering the same membership does not write again");

        var changed = new TaskCompletionSource<CpuPolicy>(TaskCreationOptions.RunContinuationsAsynchronously);
        var next = 0;
        var moved = new InheritedCpuPolicy(life, notices, () => live,
            _ => ++next == 1 ? changed.Task : Task.FromResult(project), () => 300,
            (captured, allocations) =>
            {
                Check(captured == live && allocations.Single().Terminal == b, "a removed terminal is never targeted");
                return Task.FromResult(new CpuBudgetResult("updated", NoticeSeverity.Information));
            }, () => { });
        var updating = moved.CheckAsync();
        live = target with { Screens = [other] };
        changed.SetResult(project);
        await updating;
        Check(next == 2 && notices.Texts.Last() == "updated", "recheck the target after a layout change");

        await RefreshDuringWriteAsync(target, NoticeSeverity.Warning, report: true);
        await RefreshDuringWriteAsync(target, NoticeSeverity.Failure, report: true);
        await RefreshDuringWriteAsync(target, NoticeSeverity.Success, report: false);
        await RefreshDuringWriteAsync(target, NoticeSeverity.Warning, report: false, close: true);

        var late = new TaskCompletionSource<CpuPolicy>(TaskCreationOptions.RunContinuationsAsynchronously);
        var closing = new InheritedCpuPolicy(life, notices, () => live, _ => late.Task, () => 300,
            (_, _) => throw new Exception("No writes after close."), () => { });
        var reading = closing.CheckAsync();
        life.Ending = true;
        late.SetResult(project);
        await reading;
        Check(notices.Texts is ["applied", "updated"], "a late read does not publish on close");
    }

    private static async Task RefreshDuringWriteAsync(BudgetTarget target, NoticeSeverity severity, bool report,
        bool close = false)
    {
        var life = new StandInLife();
        var notices = new StandInNotices();
        var live = target;
        var pending = new TaskCompletionSource<CpuBudgetResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var writes = 0;
        var policy = new InheritedCpuPolicy(life, notices, () => live,
            _ => Task.FromResult(new CpuPolicy(WorkspaceBudget.Empty, 400)), () => 300,
            (captured, _) =>
            {
                if (++writes == 1) return pending.Task;
                Check(captured == live, "the next write uses the changed layout");
                return Task.FromResult(new CpuBudgetResult("current", NoticeSeverity.Success));
            }, () => { });

        var checking = policy.CheckAsync();
        live = target with { Screens = [target.Screens[1]] };
        policy.Refresh();
        Check(writes == 1, "refresh waits for the previous write");
        life.Ending = close;
        var message = severity == NoticeSeverity.Success ? "previous" : "Partial changes may remain. Review PID 42.";
        pending.SetResult(new(message, severity));
        await checking;
        if (close)
            Check(writes == 1 && notices.Texts.Count == 0, "a late write stays silent after close");
        else
            Check(writes == 2 && (report ? notices.Texts.SequenceEqual([message, "current"]) : notices.Texts is ["current"]),
                $"refresh preserves write warnings and failures but drops stale success ({severity})");
    }

    private static void Check(bool success, string what)
    {
        if (!success) throw new InvalidOperationException("Inherited CPU: " + what);
    }
}
