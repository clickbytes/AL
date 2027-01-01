namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    internal const string AgentHistoryPage = AgentHistoryPanel.Name;
    private AgentHistoryView agentHistory => parts.Terminals.History.View;
    private AgentStartButton historyAgent = null!;
    private AgentStartButton firstHistoryAgent = null!;

    private AgentHistoryView BuildAgentHistory()
    {
        historyAgent = BuildAgentStartButton("AgentHistoryStartAgent",
            WorkspaceButtonStyle.CreateOutline("", Accent, Accent));
        firstHistoryAgent = BuildAgentStartButton("EmptyStartAgent", WorkspaceButtonStyle.CreateOutline("", Text, ThemeBorder));
        var view = new AgentHistoryView(Text, Muted, Accent, ThemeBorder, ThemeBackground,
            ThemeWarning, agentBrushes, historyAgent.Button, firstHistoryAgent.Button, Services.AgentStates);
        var resume = new AgentHistoryResume(parts.Sessions.Resume, Seen, controller, Notices,
            ReadAgentProfilesAsync, ResumeConversationAsync, RecoveryError);
        Closed += (_, _) => parts.Terminals.History.Dispose();
        return parts.Terminals.History.Bind(view, resume, SelectAsync, SetProjectFolderAsync, Notices);
    }

    private void RefreshHistoryStates() => parts.Terminals.History.RefreshStates();
    internal Task OpenAgentHistoryAsync(Guid? project = null) => parts.Terminals.History.OpenAsync(project);
}
