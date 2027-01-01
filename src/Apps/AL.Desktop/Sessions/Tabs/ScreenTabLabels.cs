using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>Updates names and badges in place, preserving focus and scroll position.</summary>
internal sealed class ScreenTabLabels(WorkspaceTabs tabs, IPanes panes, ScreenNames names, WindowSnapshotMap snapshotMap,
    Func<Guid, string?> restoredProfile, AgentPaneTitle titles, AgentStates agents, ScreenBells bells, TabChrome chrome)
{
    private readonly Dictionary<Guid, (TextBlock Title, TextBlock Count, AgentStateBadge Agent, TabCpuIndicator Meter)> visible = [];

    internal void Clear() => visible.Clear();

    internal void Add(Guid screen, TextBlock title, TextBlock count, AgentStateBadge badge, TabCpuIndicator meter) =>
        visible.Add(screen, (title, count, badge, meter));

    internal void Update()
    {
        // Every theme change ends here, also a preview, and the terminal already has that theme.
        chrome.Agents.Apply(new ThemeColors(chrome.Theme.Shown));
        for (var index = 0; index < tabs.Views.Count; index++)
        {
            var tab = tabs.Views[index];
            if (!visible.TryGetValue(tab.ViewId, out var labels)) continue;
            var layout = panes.Layouts.GetValueOrDefault(tab.ViewId);
            var first = layout?.Panes.FirstOrDefault();
            var session = first is null ? null : panes.Views.GetValueOrDefault(first.PaneId)?.Controller.Current;
            var profile = session?.Shell ?? (first is not null ? restoredProfile(first.PaneId) : null);
            var name = names.Title(tab.ViewId, index);
            var rang = bells.IsMarked(tab.ViewId);
            labels.Title.Text = (rang ? "● " : "") + WorkspaceMarkerCaption.Format(name, snapshotMap.MarkerId(tab.ViewId),
                chrome.Theme.Committed.Name == "Contrast");
            var count = layout?.Panes.Count ?? 1;
            labels.Count.Text = count > 1 ? $"×{count}" : "";
            labels.Count.IsVisible = count > 1;
            var detail = session is null ? "" : session.Exited ? " · Exited" : $" · PID {session.ProcessId}";
            var hint = $"{name} · {count} {(count == 1 ? "pane" : "panes")}" +
                (profile is null ? "" : $" · {titles.For(session?.Id, profile)}") + detail;
            var status = agents.Urgent(panes.SessionsOf(tab));
            labels.Agent.Show(status);
            labels.Meter.Describe(status is null ? hint : $"{hint} · {status.Description}");
        }
    }
}
