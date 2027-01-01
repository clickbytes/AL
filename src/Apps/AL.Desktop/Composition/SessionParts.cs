using AL.Workspaces;

namespace AL.Desktop;

/// <summary>The sessions of the person: overview, recovery, catalog, projects and ended terminals.</summary>
internal sealed class SessionParts
{
    internal SessionParts(WindowContext window, PartOwner owner)
    {
        Closing = new(window.Host, window.Phases, window.Place, window.Dialogs, window.Notices);
        SessionName = new(window.Phases, window.Workspace, window.Services.Stores, window.Dialogs, window.Activity,
            window.Notices, window.Pages);
        Actions = new(window.Windows, window.Life, window.Host, window.Active, window.Panes, window.Dialogs, window.Notices);
        Tree = new(window.Windows, window.Services.Accounts, window.Services.AgentStates,
            open => open.Parts.Sessions.Labels);
        Inventory = owner.Own(new OverviewInventory(window.Host, window.Windows, window.Life,
            new(window.Services.Accounts, window.Services.AgentStates), Tree, window.Sides.Explorer, window.Redraw));
    }

    internal static BackgroundSessions CreateBackground(WindowContext window, TerminalOwners owners, Action refresh) =>
        new(owners, window.Host, window.Life, window.Activity, window.Dialogs, window.Notices, window.Services.Titles, refresh);

    internal static EndedPanes CreateEnded(WindowContext window, PanesClosing closing, Action<Guid, Guid, bool> schedule,
        EndedPaneActions actions, Func<WorkspacePane, int?, Pane> create,
        Action<Guid, Guid, WorkspaceLayout, Pane, Pane> replace, Action<Guid, Guid, Pane, WorkspacePaneSnapshot> recovery) =>
        new(window.Windows.Own, window.Active, window.Navigation, closing, schedule,
            new(window.Panes, window.Identities, window.Services.Titles, window.Services.SessionProfiles,
                window.Layout, window.Notices, actions, create, replace, recovery));

    private Lazy<RecoveryParts>? recovery;
    internal void BindRecovery(Func<RecoveryParts> create) => recovery = new(create);
    internal RecoveryParts Recovery => recovery?.Value ?? throw new InvalidOperationException("Recovery has not been built.");

    internal CatalogSnapshots Snapshots { get; set; } = null!;

    internal AgentResumeState Resume { get; } = new();
    internal CloseQuestions Closing { get; }
    internal OverviewActions Actions { get; }
    internal ExplorerTree Tree { get; }
    internal OverviewInventory Inventory { get; }
    internal ExplorerSessionName SessionName { get; }

    private ExplorerBinding? binding;
    internal ExplorerBinding Explorer => binding ?? throw new InvalidOperationException("Explorer has not been built.");
    internal ExplorerNavigation Navigation => Explorer.Navigation;
    private ExplorerLabels Labels => Explorer.Labels;

    internal void BindExplorer(WindowContext window, WindowSnapshotMap markers, ScreenLayoutState screens, Func<bool> visible,
        Action afterSelection, ExplorerMenus menus, Func<OverviewNode, Task> rename)
    {
        var labels = new ExplorerLabels(window.Identities, window.ScreenNames, markers, window.Theme);
        binding = new(labels, new(window.Windows, screens, visible, afterSelection),
            new(window.Windows.Own, labels, window.Dialogs, window.Layout, window.Redraw), menus, rename);
    }

    internal sealed record ExplorerBinding(ExplorerLabels Labels, ExplorerNavigation Navigation,
        ExplorerNodeName NodeName, ExplorerMenus Menus, Func<OverviewNode, Task> Rename);
}
