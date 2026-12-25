using AL.Agents;
using AL.Commands;
using Avalonia.Automation;
using Avalonia.Controls;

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

    private void PublishAccountCommands() => PublishAgentCommands(AgentAccounts.Shared.CommandProfiles(),
        profile => RunAccountCommandAsync(() => StartAgentAsync(new AgentLaunch(profile.ProfileId))),
        profile => RunAccountCommandAsync(() => StartAgentShellAsync(profile.ProfileId)),
        (profile, axis) => RunAccountCommandAsync(() => SplitWithAgentAsync(profile.ProfileId, axis)));

    // The start says what happened in a notice. The command reports the same line and posts nothing again.
    private async Task<CommandOutcome> RunAccountCommandAsync(Func<Task> start) =>
        CommandOutcome.From(await Notices.PostedByAsync(start));

    private void AddAccountItems(ScreenOptionsMenu menu)
    {
        var accounts = AgentAccounts.Shared.CommandProfiles();
        if (accounts.Count == 0) return;
        var generation = controller.Generation;
        bool Available() => CommandsAvailable && CanLaunch && controller.Generation == generation;
        menu.Section("Agent accounts");
        foreach (var account in accounts)
        {
            var label = $"{account.AdapterName} · {account.ProfileName}";
            var item = menu.AddAction(label, WorkspaceIcon.Terminal, CanLaunch);
            ScreenOptionsMenu.ShowTrimmed(item, label);
            AutomationProperties.SetName(item, label);
            Add($"Start {account.AdapterName}", $"Start {label}",
                () => StartAgentAsync(new AgentLaunch(account.ProfileId)));
            Add("Open shell with this account", $"Open shell with {label}",
                () => StartAgentShellAsync(account.ProfileId));
            foreach (var axis in Enum.GetValues<WorkspaceAxis>())
                Add($"{AgentSplitMenu.Direction(axis)} with {account.AdapterName}",
                    $"{AgentSplitMenu.Direction(axis)} with {label}", () => SplitWithAgentAsync(account.ProfileId, axis));

            void Add(string header, string name, Func<Task> start)
            {
                var action = new MenuItem { Header = header, FontSize = WorkspaceStyle.FontSize };
                AutomationProperties.SetName(action, name);
                action.Click += async (_, _) => { if (Available()) await start(); };
                item.Items.Add(action);
            }
        }
    }
}
