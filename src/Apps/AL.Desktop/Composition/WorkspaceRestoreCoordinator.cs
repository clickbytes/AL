using AL.Workspaces;

namespace AL.Desktop;

internal static class WorkspaceRestoreCoordinator
{
    internal static async Task<IReadOnlyList<TerminalWindow>> OpenAsync(WorkspaceContext workspace,
        WorkspaceRestoreSelection selection, IReadOnlyList<WorkspacePaneRestore> plans, Func<bool> canceled,
        bool resume = false, TerminalWindow? neighbour = null, bool ownPlace = false)
    {
        var batch = new WorkspaceRestoreBatch(context => TerminalWindow.CreateForRestore(context, neighbour?.Services));
        var result = await batch.OpenAsync(workspace, selection, plans, canceled, resume, neighbour?.Context.Windows.Own, ownPlace);
        return result.Select(TerminalWindow.FromRestore).ToArray();
    }
}
