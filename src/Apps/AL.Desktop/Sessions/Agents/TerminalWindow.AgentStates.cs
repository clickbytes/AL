using AL.Session.Contracts;
using Avalonia.Automation;
using Avalonia.Controls;

namespace AL.Desktop;

// Shows the reported agent states on the tabs and headers of this window.
internal sealed partial class TerminalWindow
{
    private readonly AgentStateBrushes agentBrushes = new();
    private readonly Dictionary<Guid, (AgentStateBadge Badge, TabCpuIndicator Meter, string Hint)> sessionAgentBadges = [];

    private void ConfigureAgentStates()
    {
        controller.ProgramsReported = programs => AgentStates.Shared.Report(controller, programs);
        Opened += (_, _) =>
        {
            AgentStates.Shared.Changed -= AgentStatesChanged;
            AgentStates.Shared.Changed += AgentStatesChanged;
            AgentAttentionMonitor.Shared.Start();
        };
        // Coming back to a window shows its terminal at once, without waiting for the next tick.
        Activated += (_, _) => AgentAttentionMonitor.Shared.Evaluate();
        Closed += (_, _) => AgentStates.Shared.Changed -= AgentStatesChanged;
    }

    private void AgentStatesChanged()
    {
        if (closing) return;
        ShowWaitingAgents();
        Refresh();
        UpdateScreenTabLabels();
        foreach (var pane in panes.Values) pane.RefreshHeader();
        var windows = OpenSessionWindows();
        foreach (var id in sessionAgentBadges.Keys) ShowSessionAgent(id, windows);
    }

    /// <summary>The terminals of one screen: what its panes are attached to, or what its layout saves.</summary>
    private IEnumerable<Guid> ScreenTerminals(WorkspaceTab tab)
    {
        if (!layouts.TryGetValue(tab.ViewId, out var layout)) return [tab.SessionId];
        return layout.Panes.Select(leaf => panes.GetValueOrDefault(leaf.PaneId)?.Controller.Current?.Id ?? leaf.SessionId)
            .OfType<Guid>();
    }

    private AgentStatus? WorkspaceAgent(Guid workspace, IEnumerable<TerminalWindow> windows) =>
        AgentStates.Shared.Urgent(windows.Where(window => window.Workspace.Id == workspace)
            .SelectMany(window => window.tabs.Views.SelectMany(window.ScreenTerminals)));

    private void ShowSessionAgent(Guid workspace, TerminalWindow[] windows)
    {
        var (badge, meter, hint) = sessionAgentBadges[workspace];
        var status = WorkspaceAgent(workspace, windows);
        badge.Show(status);
        meter.Describe(status is null ? hint : $"{hint} · {status.Description}");
    }
}
