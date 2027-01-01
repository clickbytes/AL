using AL.Agents;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>The history and workspace recovery share a single pending conversation resume.</summary>
internal sealed class AgentHistoryResume(AgentResumeState state, IWindowLife life, SessionController host,
    NoticeLog notices, Func<Task<IReadOnlyList<AgentProfile>?>> readProfiles,
    Func<AgentLaunch, Func<bool>, Task> resume, Func<Exception, bool> expected)
{
    internal async Task<string> RunAsync(AgentHistoryRow row, AgentHistoryConversation conversation, bool askFolder)
    {
        if (life.Ending || state.Running) return "Finish the current resume first.";
        state.Running = true;
        try
        {
            IReadOnlyList<AgentProfile>? profiles = null;
            var unread = await notices.PostedByAsync(async () => profiles = await readProfiles());
            if (profiles is null) return unread?.Text ?? "";
            if (RecoveryAccounts.Refusal(row.AdapterId, row.ProfileId, profiles, AgentProfileDirectory.IsAvailable) is { } refusal)
                return refusal;
            var generation = host.Generation;
            var resumed = await notices.PostedByAsync(() => resume(new AgentLaunch(row.ProfileId,
                AgentStartMode.Resume, conversation.Id, askFolder ? null : row.Folder, askFolder),
                () => !life.Ending && host.Generation == generation));
            return resumed?.Text ?? "";
        }
        catch (Exception failure) when (expected(failure))
        {
            return "Cannot resume this conversation. Check its account and folder.";
        }
        finally { state.Running = false; }
    }
}
