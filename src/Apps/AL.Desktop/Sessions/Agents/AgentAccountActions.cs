using AL.Agents;
using AL.Commands;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Account commands, menus and their subscription to the shared account list.</summary>
internal sealed class AgentAccountActions(AgentAccounts accounts, AgentSignInStates signIns,
    AgentLaunchCoordinator launcher, NoticeLog notices, ContributedCommands commands,
    Func<Task> settings, Func<Task> add, Action changed, Action<string> approved, IWindowLife life) : IDisposable
{
    internal void Open()
    {
        Dispose();
        accounts.Changed += Changed;
        accounts.ProgramApproved += approved;
        PublishAccountCommands();
        _ = accounts.ReloadAsync();
    }

    public void Dispose()
    {
        accounts.Changed -= Changed;
        accounts.ProgramApproved -= approved;
    }

    private void Changed()
    {
        if (life.Ending) return;
        PublishAccountCommands();
        changed();
    }

    internal string AccountTitle(SessionInfo session) =>
        AgentPaneTitle.Compose(session.Shell, accounts.LabelFor(session.Id));

    private void PublishAccountCommands() => AgentCommandSource.Publish(commands, accounts.CommandProfiles(),
        profile => RunAccountCommandAsync(() => launcher.StartAgentAsync(new AgentLaunch(profile.ProfileId))),
        profile => RunAccountCommandAsync(() => launcher.StartAgentShellAsync(profile.ProfileId)),
        (profile, axis) => RunAccountCommandAsync(() => launcher.SplitWithAgentAsync(new AgentLaunch(profile.ProfileId), axis)));

    // The start command of an account says whether it is signed in.
    internal WorkspaceCommand WithSignInState(WorkspaceCommand command)
    {
        var profile = accounts.CommandProfiles()
            .FirstOrDefault(account => command.Id == "contributed:" + AgentCommands.Id(account));
        return profile is null ? command
            : command with { Target = AccountMenu.State(signIns.LastKnown(profile.ProfileId)) };
    }

    // The start says what happened in a notice. The command reports the same line and posts nothing again.
    internal async Task<CommandOutcome> RunAccountCommandAsync(Func<Task> start) =>
        CommandOutcome.From(await notices.PostedByAsync(start));

    /// <summary>
    /// The account rows of a menu. With an axis a row splits the pane that <paramref name="select"/> activates.
    /// </summary>
    internal AccountMenu BuildAccountMenu(WorkspaceAxis? axis = null, Func<bool>? select = null)
    {
        var order = AgentCatalog.BuiltIn.Adapters.Select(adapter => adapter.Id).ToList();
        // The agents first, and the accounts of each in the order of the accounts page.
        var profiles = accounts.Profiles.Where(profile => order.Contains(profile.AdapterId))
            .OrderBy(profile => order.IndexOf(profile.AdapterId)).ToArray();
        return new(profiles, accounts.Label, signIns, launcher.AccountFolderAsync, new(
            async launch =>
            {
                if (axis is not { } direction) await launcher.StartAgentAsync(launch);
                else if (select?.Invoke() != false) await launcher.SplitWithAgentAsync(launch, direction);
            },
            // A shell with an account opens on a screen of its own, so the split menus do not offer it.
            axis is null ? async profile => await launcher.StartAgentShellAsync(profile) : null,
            add, settings));
    }
}
