using AL.Agents;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;

namespace AL.Desktop;

// Resumes agent tools on a named account. Starting itself is StartAgentAsync.
internal sealed partial class TerminalWindow
{
    private enum OpenConversationAction { Cancel, GoToPane, Copy }

    private bool resumingAgent;

    private async Task<IReadOnlyList<AgentProfile>?> ReadAgentProfilesAsync()
    {
        try { return await Task.Run(() => AgentProfileStore.OpenDefault().List()); }
        catch (Exception e) when (RecoveryError(e))
        {
            Notify("Cannot read the agent accounts. Nothing was started.", NoticeSeverity.Failure);
            return null;
        }
    }

    private async Task ResumeSavedAgentAsync(SessionRecoveryProfile saved, Func<bool> current)
    {
        if (resumingAgent) return;
        resumingAgent = true;
        try
        {
            saved.Validate();
            if (await ReadAgentProfilesAsync() is not { } profiles || !current()) return;
            var account = saved.AgentProfileId;
            if (account is null)
            {
                var chosen = await ChooseRecoveryAccountAsync(saved.Tool, profiles);
                if (chosen is null || !current() || await ReadRecoveryProfileAsync() != saved || !current()) return;
                account = chosen.Value.ProfileId;
                if (chosen.Value.Save)
                {
                    var id = Workspace.Id;
                    var name = Workspace.DisplayName;
                    saved = saved with { AgentProfileId = account };
                    await Task.Run(() => WorkspaceStorage.Recovery().Save(id, saved.Protect(id), name));
                    if (!current()) return;
                }
            }
            if (RecoveryAccounts.Refusal(saved.Tool, account.Value, profiles, AgentProfileDirectory.IsAvailable) is { } refusal)
            {
                Notify(refusal, NoticeSeverity.Warning);
                return;
            }
            var launch = saved.Reference.Length == 0
                ? new AgentLaunch(account.Value, AgentStartMode.PickConversation, Folder: saved.Folder)
                : new AgentLaunch(account.Value, AgentStartMode.Resume, saved.Reference, saved.Folder);
            await ResumeConversationAsync(launch, current);
        }
        catch (Exception e) when (RecoveryError(e))
        {
            Notify("Cannot resume the saved tool. Check its account, reference and recovery folder.", NoticeSeverity.Failure);
        }
        finally { resumingAgent = false; }
    }

    /// <summary>Starts the launch, unless its conversation is already open and the user does not want a copy.</summary>
    private async Task ResumeConversationAsync(AgentLaunch launch, Func<bool> current)
    {
        var generation = controller.Generation;
        if (launch is { Start: AgentStartMode.Resume, ConversationId: { } conversation })
        {
            var recorded = await AgentRunRecords.ReadCurrentConversationsAsync();
            var host = await controller.ReadSessionHostInventoryAsync(CancellationToken.None);
            if (!current()) return;
            if (host is null || host.Generation != generation)
            {
                Notify("Cannot check the open terminals. Nothing was started.", NoticeSeverity.Failure);
                return;
            }
            if (AgentConversations.Shared.FindOpen(conversation, generation, host.Sessions, recorded) is { } open)
            {
                var action = await AskAboutOpenConversationAsync(FindSessionView(open) is not null);
                if (!current()) return;
                if (action == OpenConversationAction.GoToPane) await GoToSessionAsync(open);
                if (action != OpenConversationAction.Copy) return;
                launch = launch with { Start = AgentStartMode.Fork };
            }
        }
        if (await StartAgentAsync(launch) is not { } started) return;
        AgentSessionProfiles.Shared.Remember(started.Id, launch.ProfileId);
        if (launch is { Start: AgentStartMode.Resume, ConversationId: { } resumed })
            AgentConversations.Shared.Record(generation, started.Id, resumed);
    }

    private async Task StartPaneAgentAsync(Guid id, WorkspacePaneView view, WorkspacePaneSnapshot binding, AgentStartMode start,
        string? conversation = null)
    {
        if (resumingAgent || binding.AgentProfileId is not { } account) return;
        var generation = controller.Generation;
        bool Current() => !closing && controller.Connected && !controller.Busy && controller.Generation == generation &&
            panes.GetValueOrDefault(id) == view && restoredPaneBindings.GetValueOrDefault(id) == binding;
        if (!Current()) return;
        resumingAgent = true;
        try
        {
            if (await ReadAgentProfilesAsync() is not { } profiles || !Current()) return;
            if (RecoveryAccounts.Refusal(null, account, profiles, AgentProfileDirectory.IsAvailable) is { } refusal)
            {
                Notify(refusal, NoticeSeverity.Warning);
                return;
            }
            if (await ReadRecoveryProfileAsync() is not { } settings || !Current()) return;
            var folder = RecoveryFolder.IsAvailable(settings.Folder) ? settings.Folder : null;
            await StartAgentAsync(new AgentLaunch(account, start, conversation, folder), id);
        }
        finally { resumingAgent = false; }
    }

    /// <summary>Starts the agent in the empty saved pane. Null when the pane does not show it.</summary>
    private async Task<SessionInfo?> StartAgentInPaneAsync(Guid paneId, Guid account,
        Func<SessionController, Task<SessionInfo?>> create)
    {
        SessionInfo? started = null;
        string? refusal = null;
        var tab = layouts.FirstOrDefault(item => item.Value.Panes.Any(leaf => leaf.PaneId == paneId)).Key;
        var shown = await StartInRestoredPaneAsync(tab, paneId, async (saved, generation, current) =>
        {
            started = await PaneAgentLauncher.StartAsync(account, generation,
                () => current() && saved.AgentProfileId == account, create, message => refusal = message,
                ReportFromTerminal);
            return started is null ? null : new WorkspaceSessionLink(generation, started.Id);
        });
        if (shown is not null) return started;
        if (!closing)
            SayAgent(started is null ? refusal ?? "The saved pane changed. Nothing was started."
                : "The agent started, but this pane could not show it. Open it from Explorer.", NoticeSeverity.Warning);
        return null;
    }

    private async Task<(Guid ProfileId, bool Save)?> ChooseRecoveryAccountAsync(string tool,
        IReadOnlyList<AgentProfile> profiles)
    {
        var accounts = RecoveryAccounts.For(tool, profiles);
        if (accounts.Length == 0)
        {
            Notify(RecoveryAccounts.NoAccount(tool) + " Nothing was started.", NoticeSeverity.Warning);
            return null;
        }
        var choices = new ComboBox
        {
            Name = "ResumeAccount", MinWidth = 320,
            ItemsSource = accounts.Select(profile => new RecoveryAccountChoice(profile.Id, profile.Name)).ToArray()
        };
        AutomationProperties.SetName(choices, "Account");
        var save = new CheckBox { Name = "SaveResumeAccount", Content = "Remember this account for this session", IsChecked = true, Foreground = Text };
        var cancel = ActionButton("Cancel");
        cancel.IsCancel = true;
        var resume = ActionButton("Resume", WorkspaceButtonVariant.Primary);
        resume.Name = "ResumeOnAccount";
        resume.IsEnabled = false;
        var content = new StackPanel
        {
            Margin = new Thickness(18), Spacing = 10,
            Children =
            {
                CliText("These settings name no account. Choose the account that started the conversation.", Text),
                choices, save, CliActions(cancel, resume)
            }
        };
        var dialog = CliDialog("Choose account", 440, content);
        dialog.SizeToContent = SizeToContent.Height;
        choices.SelectionChanged += (_, _) => resume.IsEnabled = choices.SelectedItem is RecoveryAccountChoice;
        cancel.Click += (_, _) => CloseAlDialog(dialog);
        resume.Click += (_, _) =>
        {
            if (choices.SelectedItem is RecoveryAccountChoice { ProfileId: { } profile })
                CloseAlDialog(dialog, (ValueTuple<Guid, bool>?)(profile, save.IsChecked == true));
        };
        return await ShowAlDialogAsync<(Guid, bool)?>(dialog, () => choices.Focus());
    }

    private async Task<OpenConversationAction> AskAboutOpenConversationAsync(bool shown)
    {
        var cancel = ActionButton("Cancel");
        cancel.IsCancel = true;
        var copy = ActionButton("Continue in a copy",
            shown ? WorkspaceButtonVariant.Secondary : WorkspaceButtonVariant.Primary);
        copy.Name = "ContinueConversationCopy";
        var go = ActionButton("Go to open pane", WorkspaceButtonVariant.Primary);
        go.Name = "GoToConversationPane";
        go.IsVisible = shown;
        var content = new StackPanel
        {
            Margin = new Thickness(18), Spacing = 12,
            Children =
            {
                CliText(shown ? "This conversation is already open in another pane."
                    : "This conversation is already running in a terminal that no window shows. Open it from Explorer.", Text),
                CliText("A copy continues from the same point and leaves the original unchanged.", Muted),
                CliActions(cancel, copy, go)
            }
        };
        var dialog = CliDialog("Conversation already open", 440, content);
        dialog.SizeToContent = SizeToContent.Height;
        cancel.Click += (_, _) => CloseAlDialog(dialog, OpenConversationAction.Cancel);
        copy.Click += (_, _) => CloseAlDialog(dialog, OpenConversationAction.Copy);
        go.Click += (_, _) => CloseAlDialog(dialog, OpenConversationAction.GoToPane);
        return await ShowAlDialogAsync<OpenConversationAction>(dialog, () => cancel.Focus());
    }

    private (TerminalWindow Window, Guid Screen, Guid? Pane)? FindSessionView(Guid session)
    {
        foreach (var window in OpenSessionWindows())
        {
            foreach (var (screen, layout) in window.layouts)
                if (window.tabs.FindView(screen) is not null &&
                    layout.Panes.FirstOrDefault(leaf => leaf.SessionId == session) is { } leaf)
                    return (window, screen, leaf.PaneId);
            if (window.tabs.Views.FirstOrDefault(tab => tab.SessionId == session) is { } tab)
                return (window, tab.ViewId, null);
        }
        return null;
    }

    private async Task GoToSessionAsync(Guid session)
    {
        if (FindSessionView(session) is not var (window, screen, pane)) return;
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.tools.ReturnToTerminal();
        window.Activate();
        await window.SelectViewAsync(screen);
        if (pane is { } id && window.displayedTab == screen) window.FocusPane(id);
        window.RestoreWorkspaceFocus();
    }
}
