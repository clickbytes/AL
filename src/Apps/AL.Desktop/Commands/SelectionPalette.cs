using AL.Commands;

namespace AL.Desktop;

// Registration and execution have separate checks. Visible entries keep their target,
// and the dispatcher rechecks the capability against the live session on invocation.
internal sealed class SelectionPalette(Guid? view, Func<bool> current, Func<string, Guid?, Task<string>> invoke)
{
    internal Task RunAsync(Func<Task> execute) => current() ? execute() : Task.CompletedTask;

    internal IEnumerable<WorkspaceCommand> Screen(Guid screen, Guid pane, Func<Guid, Guid?, Task> rename,
        string recoveryTitle, Func<Guid, Task>? recover, string screenLabel, string paneLabel)
    {
        yield return new("Rename screen…", "", () => RunAsync(() => rename(screen, null)), Category: PaletteCategory.Screen, Target: screenLabel, Id: "screen.rename", TargetId: screen);
        yield return new("Rename pane…", "", () => RunAsync(() => rename(screen, pane)),
            "rename terminal panel", PaletteCategory.Pane, paneLabel, Id: "pane.rename", TargetId: pane);
        if (recover is not null)
            yield return new(recoveryTitle, "", () => RunAsync(() => recover(screen)), "restart recovery missing terminals", PaletteCategory.Screen, screenLabel);
    }

    internal IEnumerable<WorkspaceCommand> Inspect(bool canInspect, bool canSplit)
    {
        if (view is not null && canInspect)
            yield return new("Inspect terminal resources", "",
                () => RunAsync(() => invoke(CapabilityRegistry.InspectResources, view)),
                "Inspect session resources", PaletteCategory.Terminal);
        if (canSplit)
            yield return new("Toggle read-only split", "",
                () => RunAsync(() => invoke(CapabilityRegistry.SplitView, view)), Category: PaletteCategory.Pane);
    }

    internal WorkspaceCommand End(Func<bool> terminalVisible, string target, string? unavailable) =>
        new("End terminal…", "", () => terminalVisible()
            ? RunAsync(() => invoke(CapabilityRegistry.EndSession, view)) : Task.CompletedTask, "kill stop shell", PaletteCategory.Terminal, target, unavailable, "terminal.end", view);
}
