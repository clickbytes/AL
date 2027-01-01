using AL.Workspaces;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private async Task LaunchRecipeAsync(SessionRecipe recipe)
    {
        var context = WorkspaceContext.Create();
        context.DisplayName = recipe.Name;
        var snapshot = recipe.Snapshot(context.Id);
        var plans = WindowRestorePlanner.Plan(snapshot, null, controller);
        IReadOnlyList<TerminalWindow> windows;
        using (statusBar.Activity.Begin("Opening recipe…"))
            windows = await WorkspaceRestoreCoordinator.OpenAsync(context,
                new WorkspaceRestoreSelection(snapshot, null), plans, () => closing, resume: true, neighbour: this);
        var terminals = new Dictionary<WorkspaceSessionLink, int>();
        var offers = new List<Func<Task>>();
        var started = 0;
        var index = 0;
        foreach (var pane in recipe.Leaves)
        {
            index++;
            var window = windows.FirstOrDefault(w => !w.closing && w.restoredPaneBindings.ContainsKey(pane.Id));
            if (window is null) continue;
            using var starting = window.statusBar.Activity.Begin($"Recipe pane {index} of {recipe.Panes.Count}…");
            var settings = recipe.Panes[pane.Id];
            try
            {
                var folder = await Task.Run(() => RecipePaths.Existing(recipe.Project, settings.Folder));
                if (!await window.OpenRecipePaneAsync(pane, folder) ||
                    !window.panes.TryGetValue(pane.Id, out var view) ||
                    view.Controller.Current is not { Exited: false } session) continue;
                started++;
                if (settings.Cpu is { } cpu) terminals[new(view.Controller.Generation, session.Id)] = cpu;
                if (settings.Command is { } command && view.Controller.ActiveWriter is { } writer)
                    offers.Add(() => window.OfferRecipeCommandAsync(pane, view, folder, command,
                        () => view.Controller.ActiveWriter == writer));
            }
            catch (Exception failure) when (IsMainSnapshotFailure(failure))
            {
                if (!window.closing) window.Refuse($"Could not open this pane. {failure.Message}");
            }
        }
        if (windows.FirstOrDefault(w => !w.closing) is not { } target) return;
        if (context.Capture(target, WorkspaceSnapshotKind.Automatic, null) is { } current)
            await context.SaveAsync(current);
        if (recipe.SessionCpu.HasValue || recipe.Screens.Count > 0 || terminals.Count > 0)
        {
            var policy = new WorkspaceBudget("", recipe.SessionCpu, recipe.Screens) { Terminals = terminals };
            await Task.Run(() => WorkspaceStorage.Budgets().Save(context.Id, policy, context.DisplayName));
            foreach (var window in windows) window.lastCpuMembership = null;
            await target.ReconcileCpuMembershipAsync();
        }
        if (!target.closing)
            target.Notify($"Started {started} of {recipe.Panes.Count} recipe panes.",
                started == recipe.Panes.Count ? NoticeSeverity.Success : NoticeSeverity.Warning);
        foreach (var offer in offers) await offer();
    }

    private async Task<bool> OpenRecipePaneAsync(WorkspacePaneSnapshot pane, string folder)
    {
        if (!CommandsAvailable || !AllowsAction(AL.Commands.CapabilityRegistry.NewSession) ||
            restoredPaneBindings.GetValueOrDefault(pane.Id) != pane) return false;
        if (pane.ProfileId == "generic")
            return pane.AgentProfileId is Guid account &&
                await StartAgentAsync(new AgentLaunch(account, Folder: folder), pane.Id) is not null;
        var tab = layouts.FirstOrDefault(pair => pair.Value.Panes.Any(leaf => leaf.PaneId == pane.Id)).Key;
        return await StartRestoredMainProfileAsync(tab, pane.Id, folder: folder) is not null;
    }

    private async Task OfferRecipeCommandAsync(WorkspacePaneSnapshot pane, WorkspacePaneView view, string folder,
        string command, Func<bool> sameWriter)
    {
        if (!CommandsAvailable || !sameWriter() || panes.GetValueOrDefault(pane.Id) != view) return;
        var tab = layouts.FirstOrDefault(pair => pair.Value.Panes.Any(leaf => leaf.PaneId == pane.Id)).Key;
        if (!TrySelectRestoredTab(tab)) return;
        ActivateWorkspacePane(pane.Id);
        FocusWorkspace();
        if (ActiveTerminal != view.Terminal || view.Controller.ActiveWriter is not { } writer ||
            view.Controller.Current is not { Exited: false } terminal) return;
        var current = CapturePaletteTarget(ActiveViewId);
        bool Valid() => current() && sameWriter() && !BlocksTerminalInput &&
            ActiveTerminal == view.Terminal && ActiveController == view.Controller;
        if (!await Dialogs.ConfirmAsync($"Insert into {ShellChoiceName(pane.ProfileId)} · PID {terminal.ProcessId}?",
            $"Started in {folder}\n\n{command}\n\nCheck the prompt before inserting. AL will not press Enter.",
            "Insert", ConfirmationKind.Destructive) || !Valid()) return;
        await TerminalPaste.RunAsync(view.Terminal, view.Controller, writer, Valid,
            () => Task.FromResult<string?>(command), Refuse);
    }
}
