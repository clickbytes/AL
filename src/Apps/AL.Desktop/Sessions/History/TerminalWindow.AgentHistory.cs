using AL.Agents;
using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    internal const string AgentHistoryPage = "Agent history";
    private AgentHistoryView agentHistory = null!;
    private AgentStartButton historyAgent = null!;
    private AgentStartButton firstHistoryAgent = null!;

    private AgentHistoryView BuildAgentHistory()
    {
        historyAgent = BuildAgentStartButton("AgentHistoryStartAgent",
            WorkspaceButtonStyle.CreateOutline("", Accent, Accent));
        firstHistoryAgent = BuildAgentStartButton("EmptyStartAgent", WorkspaceButtonStyle.CreateOutline("", Text, ThemeBorder));
        agentHistory = new AgentHistoryView(Text, Muted, Accent, ThemeBorder, ThemeBackground,
            ThemeWarning, agentBrushes, historyAgent.Button, firstHistoryAgent.Button, Services.AgentStates)
        {
            Load = LoadAgentHistoryAsync,
            Resume = ResumeRunAsync,
            GoTo = GoToRunAsync,
            Delete = DeleteRunsAsync,
            ChangeFolder = ChangeHistoryProjectFolderAsync
        };
        void StatesChanged()
        {
            if (!closing && tools.Current == AgentHistoryPage) agentHistory.StatesChanged();
        }
        Services.AgentStates.Changed += StatesChanged;
        // An agent that never reported a state ends without a change of states.
        controller.TerminalEnded += _ => StatesChanged();
        Closed += (_, _) => Services.AgentStates.Changed -= StatesChanged;
        return agentHistory;
    }

    /// <param name="project">Null for all runs.</param>
    internal async Task OpenAgentHistoryAsync(Guid? project = null)
    {
        if (closing) return;
        agentHistory.SetProject(project);
        var shown = tools.Current == AgentHistoryPage;
        // Entering the page reads the history. A page that is open already has to be asked.
        if (await tools.OpenAsync(AgentHistoryPage) && shown) await agentHistory.RefreshAsync();
    }

    private async Task<AgentHistoryData> LoadAgentHistoryAsync()
    {
        var (linked, inventory) = await AgentHistorySource.LinksThenSessionsAsync(AgentHistorySource.LinkedRuns,
            () => controller.ReadSessionHostInventoryAsync(CancellationToken.None));
        // Without an answer of the host the window shows the sessions it remembers.
        var sessions = inventory?.Sessions ?? (controller.Connected ? controller.Sessions : []);
        var live = sessions.Where(session => !session.Exited).Select(session => session.Id).ToHashSet();
        return await Task.Run(() => AgentHistorySource.Load(live, linked));
    }

    private async Task<string> ResumeRunAsync(AgentHistoryRow row, AgentHistoryConversation conversation, bool askFolder)
    {
        if (closing || resumingAgent) return "Finish the current resume first.";
        resumingAgent = true;
        try
        {
            IReadOnlyList<AL.Agents.AgentProfile>? profiles = null;
            var unread = await Notices.PostedByAsync(async () => profiles = await ReadAgentProfilesAsync());
            if (profiles is null) return unread?.Text ?? "";
            if (RecoveryAccounts.Refusal(row.AdapterId, row.ProfileId, profiles, AgentProfileDirectory.IsAvailable) is { } refusal)
                return refusal;
            var generation = controller.Generation;
            var resumed = await Notices.PostedByAsync(() => ResumeConversationAsync(new AgentLaunch(row.ProfileId,
                AgentStartMode.Resume, conversation.Id, askFolder ? null : row.Folder, askFolder),
                () => !closing && controller.Generation == generation));
            return resumed?.Text ?? "";
        }
        catch (Exception failure) when (RecoveryError(failure))
        {
            return "Cannot resume this conversation. Check its account and folder.";
        }
        finally { resumingAgent = false; }
    }

    private async Task<string> GoToRunAsync(Guid session)
    {
        if (FindSessionView(session) is not null) await GoToSessionAsync(session);
        else if (controller.Connected && controller.Sessions.Any(item => item.Id == session && !item.Exited))
            await SelectAsync(session);
        else return "This terminal is no longer running.";
        return "";
    }

    private async Task<string> DeleteRunsAsync(IReadOnlyList<Guid> runs)
    {
        var what = runs.Count == 1 ? "the record of the ended run in this list" : $"the records of the {runs.Count} ended runs in this list";
        if (!await ConfirmationDialog.ShowAsync(this, DialogTheme, "Delete agent history",
            $"Delete {what}? This deletes only AL’s record, not the conversation in the CLI.",
            "Delete record", ConfirmationKind.Destructive) || closing) return "";
        await Task.Run(() => AgentRunStore.OpenDefault().Delete(runs));
        await Services.Assistant.ForgetRunsAsync(runs);
        return "Deleted from AL’s history.";
    }

    private async Task<string> ChangeHistoryProjectFolderAsync(Guid project)
    {
        var changed = await Notices.PostedByAsync(() => SetProjectFolderAsync(project));
        await agentHistory.RefreshAsync();
        return changed?.Text ?? "";
    }
}
