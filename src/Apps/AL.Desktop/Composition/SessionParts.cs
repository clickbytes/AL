namespace AL.Desktop;

/// <summary>The sessions of the person: overview, recovery, catalog, projects and ended terminals.</summary>
internal sealed class SessionParts
{
    internal SessionParts(WindowContext window, PartOwner owner)
    {
        SessionName = new(window.Phases, window.Workspace, window.Services.Stores, window.Dialogs, window.Activity,
            window.Notices, window.Pages);
        Actions = new(window.Windows, window.Life, window.Host, window.Active, window.Panes, window.Dialogs, window.Notices);
        Tree = new(window.Windows, window.Services.Accounts, window.Services.AgentStates,
            open => open.Parts.Sessions.Labels);
        Inventory = owner.Own(new OverviewInventory(window.Host, window.Windows, window.Life,
            new(window.Services.Accounts, window.Services.AgentStates), Tree, window.Sides.Explorer, window.Redraw));
    }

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
