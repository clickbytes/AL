using AL.Commands;

namespace AL.Desktop;

// Registration and execution have separate checks. Visible entries keep their target,
// and the dispatcher rechecks the capability against the live session on invocation.
internal sealed class SelectionPalette(Guid? view, Func<bool> current, Func<string, Guid?, Task<string>> invoke)
{
    internal Task RunAsync(Func<Task> execute) => current() ? execute() : Task.CompletedTask;

    internal IEnumerable<WorkspaceCommand> Screen(Guid screen, Guid pane, Func<Guid, Guid?, Task> rename,
        string recoveryTitle, Func<Guid, Task>? recover)
    {
        yield return new("Rename screen…", "", () => RunAsync(() => rename(screen, null)));
        yield return new("Rename terminal…", "", () => RunAsync(() => rename(screen, pane)));
        if (recover is not null)
            yield return new(recoveryTitle, "", () => RunAsync(() => recover(screen)), "restart recovery missing terminals");
    }

    internal IEnumerable<WorkspaceCommand> Inspect(bool canInspect, bool canSplit)
    {
        if (view is not null && canInspect)
            yield return new("Inspect session resources", "",
                () => RunAsync(() => invoke(CapabilityRegistry.InspectResources, view)));
        if (canSplit)
            yield return new("Toggle read-only split", "",
                () => RunAsync(() => invoke(CapabilityRegistry.SplitView, view)));
    }

    internal WorkspaceCommand End(Func<bool> terminalVisible) =>
        new("End terminal…", "", () => terminalVisible()
            ? RunAsync(() => invoke(CapabilityRegistry.EndSession, view)) : Task.CompletedTask, "end session");
}
