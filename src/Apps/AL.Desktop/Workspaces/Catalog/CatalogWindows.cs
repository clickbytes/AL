using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Sessions may share a frame. A hidden tab still owns its layout and terminals.</summary>
internal sealed class CatalogWindows(IOpenWindows visible, Func<IEnumerable<IOpenWindow>> all)
{
    internal IOpenWindows Visible => visible;

    internal IOpenWindow? Find(Guid id) =>
        all().Where(candidate => candidate.Workspace.Id == id && !candidate.Phases.IsClosing &&
                !candidate.Phases.IsRestoringLayout && candidate.Screens.Views.Count > 0)
            .OrderByDescending(visible.Own.Place.Sessions.Contains).FirstOrDefault();

    internal IOpenWindow? Holder(Guid id) =>
        id == visible.Own.Workspace.Id && visible.Own.Screens.Views.Count > 0 ? visible.Own : Find(id);

    internal static void Focus(IOpenWindow target)
    {
        target.Navigator.LeavePage();
        target.Navigator.BringForward();
        target.Parts.Sessions.Snapshots.FocusTerminal();
    }
}

internal sealed record CatalogSnapshots(Func<WorkspaceWindowSnapshot?> Capture,
    Func<WorkspaceSnapshotKind, string?, Task<(Guid? Id, string Message, NoticeSeverity Severity)>> Save,
    Func<WorkspaceRestoreSelection, Task<string>> Restore, Action FocusTerminal);
