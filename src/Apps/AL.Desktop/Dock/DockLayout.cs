using AL.Workspaces;

namespace AL.Desktop;

// Tab operations create new arrays. Automatic saves can keep the previous arrays while a drag completes.
internal static class DockLayout
{
    internal static WorkspaceDockSnapshot Default() => new(WorkspaceDockSnapshot.DefaultWidth, false, true, 50,
        new(WorkspaceDockView.Details, Enum.GetValues<WorkspaceDockView>()), null, false);

    internal static bool IsDefault(WorkspaceDockSnapshot state) =>
        state is { Visible: false, Pinned: true, Width: WorkspaceDockSnapshot.DefaultWidth, SplitPercent: 50,
            Lower: null, View: WorkspaceDockView.Details } &&
        state.Upper.Tabs.SequenceEqual(Enum.GetValues<WorkspaceDockView>());

    internal static bool InLower(this WorkspaceDockSnapshot state, WorkspaceDockView view) =>
        state.Lower?.Tabs.Contains(view) == true;

    internal static WorkspaceDockView[] AllTabs(this WorkspaceDockSnapshot state) =>
        state.Lower is { } lower ? [.. state.Upper.Tabs, .. lower.Tabs] : state.Upper.Tabs;

    internal static WorkspaceDockSnapshot SelectTab(this WorkspaceDockSnapshot state, WorkspaceDockView view) =>
        state.InLower(view)
            ? state with { Lower = state.Lower! with { Selected = view }, LowerActive = true }
            : state with { Upper = state.Upper with { Selected = view }, LowerActive = false };

    internal static WorkspaceDockSnapshot Split(this WorkspaceDockSnapshot state)
    {
        const WorkspaceDockView assistant = WorkspaceDockView.Assistant;
        var rest = state.AllTabs().Where(view => view != assistant).ToArray();
        return state with
        {
            Upper = new(assistant, [assistant]),
            Lower = new(WorkspaceDockView.Problems, rest),
            LowerActive = false
        };
    }

    internal static WorkspaceDockSnapshot Join(this WorkspaceDockSnapshot state) => state with
    {
        Upper = new(state.View, state.AllTabs()), Lower = null, LowerActive = false
    };

    // The insertion position is measured after removing the dragged tab.
    internal static WorkspaceDockSnapshot Move(this WorkspaceDockSnapshot state, WorkspaceDockView tab, bool toLower, int index)
    {
        static WorkspaceDockGroup? Remove(WorkspaceDockGroup? group, WorkspaceDockView tab)
        {
            if (group is null) return null;
            var position = Array.IndexOf(group.Tabs, tab);
            if (position < 0) return group;
            var tabs = group.Tabs.Where(view => view != tab).ToArray();
            if (tabs.Length == 0) return null;
            return new(group.Selected == tab ? tabs[Math.Min(position, tabs.Length - 1)] : group.Selected, tabs);
        }

        WorkspaceDockGroup Insert(WorkspaceDockGroup? group)
        {
            var tabs = group?.Tabs.ToList() ?? [];
            tabs.Insert(Math.Clamp(index, 0, tabs.Count), tab);
            return new(tab, tabs.ToArray());
        }

        var upper = Remove(state.Upper, tab);
        var lower = Remove(state.Lower, tab);
        if (toLower) lower = Insert(lower);
        else upper = Insert(upper);
        if (upper is null) return state with { Upper = lower!, Lower = null, LowerActive = false };
        return state with { Upper = upper, Lower = lower, LowerActive = toLower };
    }
}
