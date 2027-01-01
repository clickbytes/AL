using AL.Agents;
using AL.Commands;
using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private void ConfigureAgentAccounts()
    {
        controller.ProfilesReported = AgentSessionProfiles.Shared.Replace;
        Opened += (_, _) =>
        {
            AgentAccounts.Shared.Changed -= AgentAccountsChanged;
            AgentAccounts.Shared.Changed += AgentAccountsChanged;
            AgentAccounts.Shared.ProgramApproved -= AgentProgramApproved;
            AgentAccounts.Shared.ProgramApproved += AgentProgramApproved;
            PublishAccountCommands();
            _ = AgentAccounts.Shared.ReloadAsync();
        };
        Closed += (_, _) =>
        {
            AgentAccounts.Shared.Changed -= AgentAccountsChanged;
            AgentAccounts.Shared.ProgramApproved -= AgentProgramApproved;
        };
    }

    private void AgentAccountsChanged()
    {
        if (closing) return;
        PublishAccountCommands();
        ShowAgentStartChoices();
        Refresh();
        UpdateScreenTabLabels();
        settingsView?.AgentAccounts.RefreshAccounts();
    }

    private void AgentProgramApproved(string adapterId) => settingsView?.AgentAccounts.ProgramApproved(adapterId);

    /// <summary>Approves the program of an agent from the accounts page. No terminal starts.</summary>
    internal async Task<bool> ApproveAgentProgramAsync(string adapterId)
    {
        if (closing || AgentCatalog.BuiltIn.Find(adapterId) is not { } adapter) return false;
        if (discoveringCli)
        {
            SayAgent("Finish the current launch or host operation first.", NoticeSeverity.Warning);
            return false;
        }
        // Shares the guard of the starts: both open the same dialogs.
        discoveringCli = true;
        try
        {
            return await new AgentProgramApproval(StartDialogs ?? new AgentStartDialogs(CliDialogs, Refuse, "Review program"),
                CliDialogs.ShowApprovalAsync, Refuse, () => !closing, StartLookup).RunAsync(adapter);
        }
        finally { discoveringCli = false; }
    }

    /// <summary>What the last list of the host says about the account of a terminal.</summary>
    internal bool RunsOnAccount(Guid session) => AgentSessionProfiles.Shared.Find(session) is not null;

    private static string AccountTitle(SessionInfo session) =>
        AgentPaneTitle.Compose(session.Shell, AgentAccounts.Shared.LabelFor(session.Id));

    private void PublishAccountCommands() => PublishAgentCommands(AgentAccounts.Shared.CommandProfiles(),
        profile => RunAccountCommandAsync(() => StartAgentAsync(new AgentLaunch(profile.ProfileId))),
        profile => RunAccountCommandAsync(() => StartAgentShellAsync(profile.ProfileId)),
        (profile, axis) => RunAccountCommandAsync(() => SplitWithAgentAsync(profile.ProfileId, axis)));

    // The start command of an account says whether it is signed in.
    private static WorkspaceCommand WithSignInState(WorkspaceCommand command)
    {
        var profile = AgentAccounts.Shared.CommandProfiles()
            .FirstOrDefault(account => command.Id == "contributed:" + AgentCommands.Id(account));
        return profile is null ? command
            : command with { Target = AccountMenu.State(AgentSignInStates.Shared.LastKnown(profile.ProfileId)) };
    }

    // The start says what happened in a notice. The command reports the same line and posts nothing again.
    private async Task<CommandOutcome> RunAccountCommandAsync(Func<Task> start) =>
        CommandOutcome.From(await Notices.PostedByAsync(start));

    /// <summary>
    /// The account rows of a menu. With an axis a row splits the pane that <paramref name="select"/> activates.
    /// </summary>
    private AccountMenu BuildAccountMenu(WorkspaceAxis? axis = null, Func<bool>? select = null)
    {
        var accounts = AgentAccounts.Shared;
        var order = AgentCatalog.BuiltIn.Adapters.Select(adapter => adapter.Id).ToList();
        // The agents first, and the accounts of each in the order of the accounts page.
        var profiles = accounts.Profiles.Where(profile => order.Contains(profile.AdapterId))
            .OrderBy(profile => order.IndexOf(profile.AdapterId)).ToArray();
        return new(profiles, accounts.Label, AgentSignInStates.Shared, AccountFolderAsync, new(
            async launch =>
            {
                if (axis is not { } direction) await StartAgentAsync(launch);
                else if (select?.Invoke() != false) await SplitWithAgentAsync(launch, direction);
            },
            // A shell with an account opens on a screen of its own, so the split menus do not offer it.
            axis is null ? async profile => await StartAgentShellAsync(profile) : null,
            AddAgentAccountAsync,
            () => OpenSettingsTargetAsync(new SettingsTarget("agents"))));
    }

    // The folder that a one-click start would use now.
    private async Task<string?> AccountFolderAsync(Guid profileId)
    {
        IAgentStartWindow window = new AgentStartWindow(this, null);
        var found = await AgentStartFolder.FindAsync(profileId, window.KnownFolderAsync, window.ChoseFolderBeforeAsync,
            window.LastRunFolderAsync, () => window.Current);
        return found.Folder;
    }

    private async Task AddAgentAccountAsync()
    {
        await OpenSettingsTargetAsync(new SettingsTarget("agents"));
        if (tools.Current == "Settings") settingsView?.AgentAccounts.NewAccount();
    }
}
