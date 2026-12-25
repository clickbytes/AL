using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed class Connection(SessionClient client) : IAsyncDisposable
{
    internal static async Task<Connection> OpenAsync(CancellationToken ct) =>
        new(await SessionClient.OpenAsync(ct));

    /// <summary>The lines that the next new terminal keeps above its screen. Null keeps the default.</summary>
    internal int? ScrollbackLines { get; set; }

    internal int OwnerProcessId => client.OwnerProcessId;
    internal bool IsControlLaneClosed => client.IsControlLaneClosed;
    internal Guid Generation => client.Generation;
    internal Task<ExtensionControlResult> StartSessionExtensionAsync(SessionTarget target, ExtensionControl request, CancellationToken ct) =>
        client.StartSessionExtensionAsync(target.Id, target.Epoch, request, ct);
    internal Task<ExtensionControlResult> InvokeSessionExtensionAsync(SessionTarget target, Guid generation,
        string capabilityId, byte[] payload, CancellationToken ct) =>
        client.InvokeSessionExtensionAsync(target.Id, target.Epoch, generation, capabilityId, payload, ct);
    internal Task<ExtensionControlResult> StopSessionExtensionAsync(SessionTarget target, Guid generation, CancellationToken ct) =>
        client.StopSessionExtensionAsync(target.Id, target.Epoch, generation, ct);
    internal Task<SessionInfo> CreateExtensionSessionAsync(ExtensionControl request, int columns, int rows,
        CancellationToken ct, string? domain) => client.SendAsync(new CreateProviderSession(request, columns, rows, domain, ScrollbackLines), ct);
    internal Task<string[]> ShellsAsync(CancellationToken ct) => client.ShellsAsync(ct);
    internal Task<SessionInfo[]> ListAsync(CancellationToken ct) => client.SendAsync(new ListSessions(), ct);
    internal Task<SessionInfo> CreateAsync(string shell, int columns, int rows, CancellationToken ct) =>
        client.SendAsync(new CreateShell(shell, columns, rows, ScrollbackLines), ct);

    internal Task<SessionInfo> CreateSshAsync(SshDestination destination, int columns, int rows, string? domain,
        CancellationToken ct) => client.SendAsync(new CreateSshSession(destination, columns, rows, domain, ScrollbackLines), ct);
    internal Task<SessionInfo> CreateInDomainAsync(string shell, int columns, int rows, string domain, CancellationToken ct) =>
        client.SendAsync(new CreateDomainShell(shell, columns, rows, domain, ScrollbackLines), ct);

    internal Task<SessionInfo> CreateInFolderAsync(string shell, int columns, int rows, string folder, string? domain,
        CancellationToken ct) =>
        client.SendAsync(new CreateFolderShell(shell, columns, rows, folder, domain, ScrollbackLines), ct);

    internal Task<TerminalDomainsSnapshot> ReadDomainsAsync(CancellationToken ct) =>
        client.SendAsync(new ListAdmissionDomains(), ct);

    internal Task<TerminalDomainsSnapshot> SetDomainLimitAsync(Guid id, long epoch, string domain, int slots, CancellationToken ct) =>
        client.SendAsync(new SetDomainSlotLimit(id, epoch, domain, slots), ct);

    internal Task<SessionInfo> CreateCliAsync(CliLaunchRequest launch, int columns, int rows, string? domain,
        CancellationToken ct) =>
        client.SendAsync(new CreateCliSession(launch, columns, rows, domain, ScrollbackLines), ct);

    internal Task<SessionInfo> CreateAgentAsync(CreateAgentSession request, CancellationToken ct) =>
        client.SendAsync(request with { ScrollbackLines = ScrollbackLines }, ct);

    internal Task<SessionInfo> CreateAgentShellAsync(CreateAgentShell request, CancellationToken ct) =>
        client.SendAsync(request with { ScrollbackLines = ScrollbackLines }, ct);

    internal Task<SessionProfile[]> ListSessionProfilesAsync(CancellationToken ct) =>
        client.SendAsync(new ListSessionProfiles(), ct);

    internal Task<SessionProgram[]> ListSessionProgramsAsync(CancellationToken ct) =>
        client.SendAsync(new ListSessionPrograms(), ct);

    internal async Task<SessionEnd?> ReadEndAsync(Guid id, CancellationToken ct) =>
        (await client.SendAsync(new ReadSessionEnd(id), ct)).End;

    internal Task<SessionInfo> AttachAsync(Guid id, CancellationToken ct) => client.SendAsync(new AttachSession(id), ct);
    internal Task<SessionInfo> ClaimAsync(Guid id, long epoch, CancellationToken ct) => client.SendAsync(new ClaimSession(id, epoch), ct);
    internal Task<SessionInfo> TakeAsync(Guid id, long epoch, CancellationToken ct) => client.SendAsync(new TakeSession(id, epoch), ct);

    internal Task<TerminalHistoryPage> ReadHistoryAsync(Guid id, long epoch, long offset, int before, CancellationToken ct) =>
        client.ReadHistoryAsync(id, epoch, offset, before, TerminalHistoryPage.Limit, ct);

    internal Task<TerminalPrompts> ReadPromptsAsync(Guid id, CancellationToken ct) =>
        client.SendAsync(new ReadSessionPrompts(id), ct);

    internal Task<View> ReadAsync(Guid id, long after, CancellationToken ct) => client.ReadAsync(id, after, ct);

    internal Task WriteAsync(Guid id, long epoch, string text, CancellationToken ct) =>
        client.WriteAsync(id, epoch, text, ct);
    internal Task ResizeAsync(Guid id, long epoch, int columns, int rows, CancellationToken ct) =>
        client.ResizeAsync(id, epoch, columns, rows, ct);
    internal Task<TerminalResourceSnapshot> ReadResourcesAsync(Guid id, CancellationToken ct) =>
        client.SendAsync(new ReadSessionResources(id), ct);

    internal Task<TerminalResourceSnapshot> SetCpuLimitAsync(Guid id, long epoch, int basisPoints, CancellationToken ct) =>
        client.SendAsync(new SetSessionCpuLimit(id, epoch, basisPoints), ct);

    internal Task DetachAsync(Guid id, CancellationToken ct) => client.SendAsync(new DetachSession(id), ct);
    internal Task CloseAsync(Guid id, long epoch, CancellationToken ct) => client.SendAsync(new CloseSession(id, epoch), ct);
    internal Task EndIdleAsync(Guid id, long epoch, CancellationToken ct) => client.SendAsync(new EndIdleSession(id, epoch), ct);
    internal async Task<bool?> ReadIdleAsync(Guid id, CancellationToken ct) =>
        (await client.SendAsync(new ReadSessionIdle(id), ct)).Idle;
    public ValueTask DisposeAsync() => client.DisposeAsync();
}
