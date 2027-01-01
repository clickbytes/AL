using AL.Workspaces;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private RecipeEditor Recipes => field ??= new(sessionOperation, Seen, Seen, Dialogs, Notices,
        Services.Accounts, Launch, () => CanCreateWorkspace, IsMainSnapshotFailure,
        new(Workspace, paneState, Notices, CaptureRecipeProject, () => Workspace.IsChangingLayout(this) ? null : CaptureRecipeLayout(),
            () => Workspace.OpenWindows.OfType<TerminalWindow>().Select(window => window.Context.Panes),
            ReadWorkspaceCpuPolicyAsync), new(statusBar.Activity, OpenRecipeWindowsAsync, IsMainSnapshotFailure));

    private Func<bool> CaptureRecipeProject()
    {
        var project = ProjectFor(Workspace.Id)?.Id;
        var folder = project is Guid id ? projectFolders.GetValueOrDefault(id) : null;
        return () => !closing && ProjectFor(Workspace.Id)?.Id == project &&
            (project is not Guid key || projectFolders.GetValueOrDefault(key) == folder);
    }

    private Task SaveRecipeAsync() => Recipes.SaveRecipeAsync();
    private Task StartRecipeAsync() => Recipes.StartRecipeAsync();
    private WorkspaceSnapshot? CaptureRecipeLayout() => Workspace.Capture(this, WorkspaceSnapshotKind.Automatic, null);

    private async Task<RecipeDestination[]> OpenRecipeWindowsAsync(WorkspaceContext context, WorkspaceSnapshot snapshot)
    {
        var plans = WindowRestorePlanner.Plan(snapshot, null, controller);
        var windows = await WorkspaceRestoreCoordinator.OpenAsync(context,
            new WorkspaceRestoreSelection(snapshot, null), plans, () => closing, resume: true, neighbour: this);
        return windows.Select(window => window.RecipeTarget()).ToArray();
    }

    private WorkspacePaneSnapshot? RecipeBinding(Guid id) => restoredPaneBindings.GetValueOrDefault(id);

    private RecipeDestination RecipeTarget() => new(paneState, statusBar.Activity, Notices, Seen,
        RecipeBinding, CaptureRecipeLayout, Budgets.Inherited.Invalidate, ReconcileCpuMembershipAsync,
        new(paneState, Seen, Seen, RecipeBinding, async (launch, id) => await StartAgentAsync(launch, id) is not null,
            async (tab, id, folder) => await StartRestoredMainProfileAsync(tab, id, folder) is not null),
        new(paneState, Seen, Seen, Seen, Dialogs, Notices, Navigate, InputScopes, id => TrySelectScreen(id),
            FocusWorkspace, ShellChoiceName));
}
