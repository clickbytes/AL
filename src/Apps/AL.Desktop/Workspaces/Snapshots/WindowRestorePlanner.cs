using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

internal static class WindowRestorePlanner
{
    private static readonly HashSet<string> SnapshotProfiles = new(StringComparer.Ordinal)
        { "cmd", "powershell", "pwsh", "generic" };
    private static readonly HashSet<string> SnapshotThemes = new(TerminalTheme.All.Select(theme => theme.Name), StringComparer.Ordinal);

    internal static string NormalizeProfile(string profile) => SnapshotProfiles.Contains(profile) ? profile : "generic";

    private static WorkspaceOwnerInventory Inventory(Guid generation, IReadOnlyList<SessionInfo> sessions) =>
        new(generation, sessions.Where(session => !session.Exited).Select(session => session.Id).ToHashSet(),
            sessions.Where(session => session.Exited).Select(session => session.Id).ToHashSet());

    internal static IReadOnlyList<WorkspacePaneRestore> Plan(WorkspaceSnapshot snapshot, Guid? paneId, SessionController controller)
    {
        var owner = controller.Connected ? Inventory(controller.Generation, controller.Sessions) : null;
        return WorkspaceRestorePlanner.Plan(snapshot, SnapshotProfiles, SnapshotThemes, owner, paneId);
    }

    internal static async Task<WorkspaceAttachPlan> ResumeAsync(WorkspaceSnapshot snapshot,
        CancellationToken token = default)
    {
        WorkspaceOwnerInventory? owner = null;
        try
        {
            await using var client = await SessionClient.OpenAsync(token);
            var sessions = await client.ListAsync(token);
            owner = Inventory(client.Generation, sessions);
        }
        catch (Exception failure) when (!token.IsCancellationRequested &&
            failure is IOException or TimeoutException or OperationCanceledException)
        {
            System.Diagnostics.Trace.TraceWarning("Session inventory is unavailable: {0}", failure.Message);
        }
        token.ThrowIfCancellationRequested();
        return WorkspaceRestorePlanner.PlanAttachments(snapshot, SnapshotProfiles, SnapshotThemes, owner);
    }
}
