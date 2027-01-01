using AL.Agents;
using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Resume only on the confirmed account. An already open conversation requires an explicit choice.</summary>
internal sealed class RecoveredAgents(IOpenWindows windows, AgentResumeState state, PaneIdentities identities,
    RecoveryProfiles settings, RecoveryPrompts prompts, INotices notices, AgentConversations conversations,
    AgentSessionProfiles accounts, Func<AgentLaunch, Guid?, Task<SessionInfo?>> startAgent)
{
    private IOpenWindow window => windows.Own;

    internal async Task ResumeSavedAgentAsync(SessionRecoveryProfile saved, Func<bool> current)
    {
        if (state.Running) return;
        state.Running = true;
        try
        {
            saved.Validate();
            if (await settings.ReadAgentProfilesAsync() is not { } profiles || !current()) return;
            var account = saved.AgentProfileId;
            if (account is null)
            {
                var chosen = await prompts.ChooseRecoveryAccountAsync(saved.Tool, profiles);
                if (chosen is null || !current() || await settings.ReadRecoveryProfileAsync() != saved || !current()) return;
                account = chosen.Value.ProfileId;
                if (chosen.Value.Save)
                {
                    var id = window.Workspace.Id;
                    var name = window.Workspace.DisplayName;
                    saved = saved with { AgentProfileId = account };
                    await Task.Run(() => WorkspaceStorage.Recovery().Save(id, saved.Protect(id), name));
                    if (!current()) return;
                }
            }
            if (RecoveryAccounts.Refusal(saved.Tool, account.Value, profiles, AgentProfileDirectory.IsAvailable) is { } refusal)
            {
                notices.Post(refusal, NoticeSeverity.Warning);
                return;
            }
            var launch = saved.Reference.Length == 0
                ? new AgentLaunch(account.Value, AgentStartMode.PickConversation, Folder: saved.Folder)
                : new AgentLaunch(account.Value, AgentStartMode.Resume, saved.Reference, saved.Folder);
            await ResumeConversationAsync(launch, current);
        }
        catch (Exception e) when (RecoveryProfiles.RecoveryError(e))
        {
            notices.Post("Cannot resume the saved tool. Check its account, reference and recovery folder.", NoticeSeverity.Failure);
        }
        finally { state.Running = false; }
    }

    /// <summary>Starts the launch, unless its conversation is already open and the user does not want a copy.</summary>
    internal async Task ResumeConversationAsync(AgentLaunch launch, Func<bool> current)
    {
        var generation = window.Host.Generation;
        if (launch is { Start: AgentStartMode.Resume, ConversationId: { } conversation })
        {
            var recorded = await AgentRunRecords.ReadCurrentConversationsAsync();
            var host = await window.Host.ReadSessionHostInventoryAsync(CancellationToken.None);
            if (!current()) return;
            if (host is null || host.Generation != generation)
            {
                notices.Post("Cannot check the open terminals. Nothing was started.", NoticeSeverity.Failure);
                return;
            }
            if (conversations.FindOpen(conversation, generation, host.Sessions, recorded) is { } open)
            {
                var action = await prompts.AskAboutOpenConversationAsync(windows.Find(open) is not null);
                if (!current()) return;
                if (action == OpenConversationAction.GoToPane) await windows.TryGoToSessionAsync(open);
                if (action != OpenConversationAction.Copy) return;
                launch = launch with { Start = AgentStartMode.Fork };
            }
        }
        if (await startAgent(launch, null) is not { } started) return;
        accounts.Remember(started.Id, launch.ProfileId);
        if (launch is { Start: AgentStartMode.Resume, ConversationId: { } resumed })
            conversations.Record(generation, started.Id, resumed);
    }

    internal async Task StartPaneAgentAsync(Guid id, Pane view, WorkspacePaneSnapshot binding, AgentStartMode start,
        string? conversation = null)
    {
        if (state.Running || binding.AgentProfileId is not { } account) return;
        var generation = window.Host.Generation;
        bool Current() => !window.Phases.IsClosing && window.Host.Connected && !window.Host.Busy && window.Host.Generation == generation &&
            window.Panes.Views.GetValueOrDefault(id) == view && identities.Saved.GetValueOrDefault(id) == binding;
        if (!Current()) return;
        state.Running = true;
        try
        {
            if (await settings.ReadAgentProfilesAsync() is not { } profiles || !Current()) return;
            if (RecoveryAccounts.Refusal(null, account, profiles, AgentProfileDirectory.IsAvailable) is { } refusal)
            {
                notices.Post(refusal, NoticeSeverity.Warning);
                return;
            }
            if (await settings.ReadRecoveryProfileAsync() is not { } profile || !Current()) return;
            var folder = RecoveryFolder.IsAvailable(profile.Folder) ? profile.Folder : null;
            await startAgent(new AgentLaunch(account, start, conversation, folder), id);
        }
        finally { state.Running = false; }
    }
}
