using System.Data.Common;
using System.Runtime.InteropServices;
using AL.Agents;

namespace AL.Desktop;

internal sealed class RecoveryProfiles(WorkspaceContext workspace, IWindowLife life, INotices notices)
{
    internal static bool RecoveryError(Exception e) => TerminalArchiveMaintenance.Expected(e) ||
        e is DbException or NotSupportedException or COMException;

    internal async Task<SessionRecoveryProfile?> ReadRecoveryProfileAsync()
    {
        var id = workspace.Id;
        try
        {
            var profile = await Task.Run(() => SessionRecoveryProfile.Read(id));
            return life.Ending || workspace.Id != id ? null : profile;
        }
        catch (Exception e) when (RecoveryError(e))
        {
            notices.Post("Cannot read recovery settings. Review or clear them before starting.", NoticeSeverity.Failure);
            return null;
        }
    }

    internal async Task<IReadOnlyList<AgentProfile>?> ReadAgentProfilesAsync()
    {
        try { return await Task.Run(() => AgentProfileStore.OpenDefault().List()); }
        catch (Exception e) when (RecoveryError(e))
        {
            notices.Post("Cannot read the agent accounts. Nothing was started.", NoticeSeverity.Failure);
            return null;
        }
    }
}
