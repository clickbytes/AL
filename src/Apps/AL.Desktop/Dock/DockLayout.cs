using AL.Workspaces;

namespace AL.Desktop;

// Tab operations create new arrays. Automatic saves can keep the previous arrays while a drag completes.
// The tools are the ones that the dock was given, in the order in which it was given them.
internal static class DockLayout
{
    internal static WorkspaceDockSnapshot Default(IReadOnlyList<string> tools) => new(
        WorkspaceDockSnapshot.DefaultWidth, false, true, 50, new(tools[0], [.. tools]), null, false);

    internal static bool IsDefault(WorkspaceDockSnapshot state, IReadOnlyList<string> tools) =>
        state is { Visible: false, Pinned: true, Width: WorkspaceDockSnapshot.DefaultWidth, SplitPercent: 50,
            Lower: null } && state.View == tools[0] && state.Upper.Tabs.SequenceEqual(tools);

    /// <summary>
    /// A saved layout with the tools that exist now: a name that no tool has is left out, a tool that the layout does
    /// not name ends the upper group, and a group without a tool disappears.
    /// </summary>
    internal static WorkspaceDockSnapshot Fit(this WorkspaceDockSnapshot saved, IReadOnlyList<string> tools)
    {
        WorkspaceDockGroup? Known(WorkspaceDockGroup? group)
        {
            if (group?.Tabs.Where(tools.Contains).ToArray() is not { Length: > 0 } tabs) return null;
            if (tabs.Contains(group.Selected)) return group with { Tabs = tabs };
            // The tool that followed the one that is gone, or else the one before it.
            var before = group.Tabs.TakeWhile(tab => tab != group.Selected).Count(tools.Contains);
            return new(tabs[Math.Min(before, tabs.Length - 1)], tabs);
        }

        var upper = Known(saved.Upper);
        var lower = Known(saved.Lower);
        var lowerActive = saved.LowerActive && upper is not null && lower is not null;
        if (upper is null) (upper, lower) = (lower, null);
        var added = tools.Where(tool => upper?.Tabs.Contains(tool) != true && lower?.Tabs.Contains(tool) != true)
            .ToArray();
        if (added.Length > 0)
            upper = upper is null ? new(added[0], added) : upper with { Tabs = [.. upper.Tabs, .. added] };
        return saved with { Upper = upper!, Lower = lower, LowerActive = lowerActive };
    }

    internal static bool InLower(this WorkspaceDockSnapshot state, string view) =>
        state.Lower?.Tabs.Contains(view) == true;

    internal static string[] AllTabs(this WorkspaceDockSnapshot state) =>
        state.Lower is { } lower ? [.. state.Upper.Tabs, .. lower.Tabs] : state.Upper.Tabs;

    internal static WorkspaceDockSnapshot SelectTab(this WorkspaceDockSnapshot state, string view) =>
        state.InLower(view)
            ? state with { Lower = state.Lower! with { Selected = view }, LowerActive = true }
            : state with { Upper = state.Upper with { Selected = view }, LowerActive = false };

    /// <summary>One tool alone above the others, of which <paramref name="beside"/> shows first.</summary>
    internal static WorkspaceDockSnapshot Split(this WorkspaceDockSnapshot state, string alone, string beside)
    {
        var rest = state.AllTabs().Where(view => view != alone).ToArray();
        return state with { Upper = new(alone, [alone]), Lower = new(beside, rest), LowerActive = false };
    }

    internal static WorkspaceDockSnapshot Join(this WorkspaceDockSnapshot state) => state with
    {
        Upper = new(state.View, state.AllTabs()), Lower = null, LowerActive = false
    };

    // The insertion position is measured after removing the dragged tab.
    internal static WorkspaceDockSnapshot Move(this WorkspaceDockSnapshot state, string tab, bool toLower, int index)
    {
        static WorkspaceDockGroup? Remove(WorkspaceDockGroup? group, string tab)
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
