namespace AL.Desktop;

/// <summary>Changes the pane and layout together, keeping focus and subscriptions on its replacement.</summary>
internal sealed class RecoveryPlacement(WindowPaneState state, IReadOnlyDictionary<Guid, WorkspaceLayoutView> screenViews,
    Action refresh, Action<WorkspaceLayout> show, Func<WorkspacePane, Guid?, Pane> create,
    Func<WorkspacePane, Guid, Pane> prepare, Action<WorkspacePane, Pane> configure)
{
    internal Pane Create(WorkspacePane pane, Guid? generation) => create(pane, generation);
    internal Pane Prepare(WorkspacePane pane, Guid generation) => prepare(pane, generation);
    internal void Configure(WorkspacePane pane, Pane view) => configure(pane, view);

    internal void Replace(Guid tab, Guid id, WorkspaceLayout next, Pane old, Pane view)
    {
        var hadFocus = old.Terminal.IsFocused;
        old.StateChanged -= refresh;
        state.Views[id] = view;
        view.StateChanged += refresh;
        state.Layouts[tab] = next;
        if (state.DisplayedScreen == tab) show(next);
        else screenViews.GetValueOrDefault(tab)?.ShowLayout(next);
        if (hadFocus && state.DisplayedScreen == tab && next.ActivePaneId == id) view.FocusTerminal();
    }
}
