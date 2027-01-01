namespace AL.Desktop;

/// <summary>What a pane says about the agent in its terminal.</summary>
internal sealed record PaneAgents(AgentAccounts Accounts, AgentStates States, AgentPaneTitle Titles)
{
    internal static PaneAgents Of(AppServices services) =>
        new(services.Accounts, services.AgentStates, services.Titles);
}
