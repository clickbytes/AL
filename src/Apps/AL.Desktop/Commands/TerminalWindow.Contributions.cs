using AL.Commands;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly CommandCatalog commandCatalog = new(capabilities);
    private ContributedCommands? contributedCommands;

    private ContributedCommands Contributed
    {
        get
        {
            if (contributedCommands is not null) return contributedCommands;
            commandCatalog.Changed += alcPanel.RefreshCommands;
            return contributedCommands = new(commandCatalog, command => ConfirmAsync($"{command.Title}?",
                "Run this command now?", "Run", ConfirmationKind.Neutral));
        }
    }

    // Call on the UI thread with all current profiles, at startup and after every profile change.
    internal void PublishAgentCommands(IReadOnlyList<AgentCommandProfile> profiles,
        Func<AgentCommandProfile, Task<string>> start, Func<AgentCommandProfile, Task<string>> shell,
        Func<AgentCommandProfile, WorkspaceAxis, Task<string>> split) =>
        AgentCommandSource.Publish(Contributed, profiles,
            () => AllowsAction(CapabilityRegistry.NewSession), start, shell, split);

    private void ShowCommandResult(CommandOutcome outcome)
    {
        status.Text = outcome.Message;
        status.Foreground = outcome.Refused ? ThemeAlert : Muted;
    }
}
