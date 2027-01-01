using AL.Discovery;
using AL.Extensions;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Starts a terminal of any kind on the host and attaches to it.</summary>
internal sealed class SessionLauncher(SessionConnection host, AttachmentState state, SessionCommands commands,
    SessionAttachment attachment, SessionInventory inventory, CancellationToken lifetime, SessionReport report)
{
    // Kept until the launch ends, so that the messages of the attachment do not replace it.
    private string? preferencesProblem;

    internal Task<SessionInfo?> CreateAsync(string shell, (int Columns, int Rows) grid, bool keepTabs) =>
        LaunchShellAsync(shell, grid, (owner, name, token) => owner.CreateAsync(name, grid.Columns, grid.Rows, token),
            !keepTabs);

    internal Task<SessionInfo?> CreateSshAsync(SshDestination destination, (int Columns, int Rows) grid,
        string? domain, bool keepTabs) =>
        LaunchAsync(grid, (owner, token) => owner.CreateSshAsync(destination, grid.Columns, grid.Rows, domain, token),
            !keepTabs);

    internal Task<SessionInfo?> CreateInDomainAsync(string shell, (int Columns, int Rows) grid, string domain) =>
        LaunchShellAsync(shell, grid, (owner, name, token) =>
            owner.CreateInDomainAsync(name, grid.Columns, grid.Rows, domain, token));

    internal Task<SessionInfo?> CreateInFolderAsync(string shell, (int Columns, int Rows) grid, string folder,
        string? domain) => LaunchShellAsync(shell, grid, (owner, name, token) =>
            owner.CreateInFolderAsync(name, grid.Columns, grid.Rows, folder, domain, token));

    internal Task<SessionInfo?> CreateCliAsync(CliApproval approval, string[] arguments, string workingDirectory,
        (int Columns, int Rows) grid, string? domain) =>
        LaunchAsync(grid, (owner, token) => owner.CreateCliAsync(
            SessionLaunchRequests.Cli(approval, arguments, workingDirectory), grid.Columns, grid.Rows, domain, token));

    internal Task<SessionInfo?> CreateAgentAsync(Guid profileId, CliApproval approval, AgentStartMode start,
        string? conversationId, string workingDirectory, (int Columns, int Rows) grid, string? domain) =>
        LaunchAsync(grid, (owner, token) => owner.CreateAgentAsync(new CreateAgentSession(profileId,
            SessionLaunchRequests.Agent(approval, workingDirectory), start, grid.Columns, grid.Rows, conversationId,
            domain), token), shellLimits: false);

    internal Task<SessionInfo?> CreateAgentShellAsync(Guid profileId, string shell, string? workingDirectory,
        (int Columns, int Rows) grid, string? domain) =>
        // The host never loads the user's startup files for an account, so they are not asked for.
        LaunchAsync(grid, (owner, token) => owner.CreateAgentShellAsync(
            new CreateAgentShell(profileId, shell, grid.Columns, grid.Rows, workingDirectory, domain), token),
            shellLimits: false);

    internal async Task<SessionInfo?> CreateExtensionSessionAsync(ExtensionPackage package, string provider,
        IReadOnlySet<string> permissions, (int Columns, int Rows) grid, string? domain)
    {
        ExtensionHostService.RequireEnabled();
        if (lifetime.IsCancellationRequested || host.Current is null || commands.Busy)
            throw new InvalidOperationException("The session host is unavailable.");
        var request = ExtensionHostService.Approve(package, permissions, provider);
        // An extension terminal has the limits that its package declares.
        return await LaunchAsync(grid, (owner, token) =>
            owner.CreateExtensionSessionAsync(request, grid.Columns, grid.Rows, token, domain), shellLimits: false);
    }

    // Every built-in shell without an account starts here, so the user's startup files are chosen in one place.
    private Task<SessionInfo?> LaunchShellAsync(string shell, (int Columns, int Rows) grid,
        Func<Connection, string, CancellationToken, Task<SessionInfo>> create, bool detach = false) =>
        LaunchAsync(grid, async (owner, token) =>
        {
            var userProfile = (await ReadPreferencesAsync(token)).LoadShellProfile;
            return await create(owner, ShellSelection.Request(shell, userProfile, inventory.HostShells), token);
        }, detach);

    private async Task<SessionInfo?> LaunchAsync((int Columns, int Rows) grid,
        Func<Connection, CancellationToken, Task<SessionInfo>> create, bool detach = false, bool shellLimits = true)
    {
        var owner = host.Current;
        SessionInfo? created = null;
        await commands.CommandAsync(async token =>
        {
            if (owner is null || owner != host.Current)
                throw new InvalidOperationException("The session host is unavailable.");
            preferencesProblem = null;
            var preferences = await ReadPreferencesAsync(token);
            owner.ScrollbackLines = preferences.ScrollbackLines;
            if (detach) await attachment.DetachCoreAsync(token);
            var session = await create(owner, token);
            token.ThrowIfCancellationRequested();
            created = session;
            attachment.Attach(session);
            state.Size = grid;
            await inventory.ListAsync(token);
            // The limits of Settings are for ordinary terminals. Agent terminals keep their own.
            if (shellLimits)
                await TerminalEndQuery.UnlessEndedAsync(owner, session.Id,
                    () => LaunchLimits.ApplyAsync(owner, session, preferences.DefaultLimits, token), token);
            if (preferencesProblem is not null) report(preferencesProblem, NoticeSeverity.Warning);
        });
        return created;
    }

    private async Task<DesktopPreferences> ReadPreferencesAsync(CancellationToken token)
    {
        var (preferences, problem) = await Task.Run(() => DesktopPreferencesStore.Open().ReadForStart(), token);
        preferencesProblem ??= problem;
        return preferences;
    }
}
