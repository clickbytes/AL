using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Creates the agent somewhere other than a new screen. Null after the reason was said.</summary>
internal delegate Task<SessionInfo?> AgentPlace(Guid account,
    Func<SessionController, (int, int), Task<SessionInfo?>> create);

/// <summary>One start, bound to the workspace, host generation and limit group at the time it was requested.</summary>
internal sealed class AgentStartWindow(SessionController host, IActivePane active, IWindowLife life, INotices notices,
    Guid workspace, AgentLaunchScreens screens, AgentPlace? place = null, Action<string>? progress = null)
    : IAgentStartWindow
{
    private readonly Guid generation = host.Generation;
    internal string? Domain { get; } = screens.Domain;

    public bool Current => !life.Ending && host.Connected && host.Generation == generation;
    public void Say(string message, NoticeSeverity severity) => notices.Post(message, severity);
    public Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync() => host.TryReadSessionProfilesAsync();

    public async Task<string?> ProposedFolderAsync()
    {
        var owner = active.Controller;
        var reported = owner.Current is { Exited: false } && owner.Generation != Guid.Empty
            ? await TerminalFolders.ReportedAsync(owner.ReadPromptsAsync) : null;
        return RecoveryFolder.IsAvailable(reported) ? reported : await ProjectFolders.ProposedForAsync(workspace);
    }

    public Task StartedAsync(Guid run) => AgentRunRecords.AssignAsync(run, workspace);

    public async Task<string?> KnownFolderAsync()
    {
        var owner = active.Controller;
        if (owner.Current is not { Exited: false } live || owner.Generation == Guid.Empty) return null;
        var folder = TerminalFolders.Suggest(live.Shell, owner.Frame) ??
            await TerminalFolders.ResolveAsync(new WorkspaceSessionLink(owner.Generation, live.Id), "");
        return RecoveryFolder.IsAvailable(folder) ? folder : null;
    }

    public Task<bool> ChoseFolderBeforeAsync(string folder) => ChosenAgentFolders.ContainsAsync(workspace, folder);

    public async Task<SessionInfo?> LaunchAsync(Guid account, Func<SessionController, (int, int), Task<SessionInfo?>> create)
    {
        progress?.Invoke("Starting agent process…");
        if (place is not null) return await place(account, create);
        if (!PrepareScreen()) return null;
        return await screens.AgentAsync(account, create);
    }

    public string? DefaultShell => screens.DefaultShell(host.Shells);

    public async Task<SessionInfo?> StartShellAsync(Guid profileId, string shell, string? folder)
    {
        if (!PrepareScreen()) return null;
        progress?.Invoke("Starting account shell…");
        return await screens.ShellAsync(profileId, shell, folder, Domain);
    }

    private bool PrepareScreen() => screens.Prepare(() => Current, () => host.Busy, Say);
}
