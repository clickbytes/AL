using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed class Connection(SessionClient client) : IAsyncDisposable
{
    internal static async Task<Connection> OpenAsync(CancellationToken ct) =>
        new(await SessionClient.OpenAsync(ct));

    internal int OwnerProcessId => client.OwnerProcessId;
    internal long OwnerStartedUtcTicks => client.OwnerStartedUtcTicks;
    internal bool IsControlLaneClosed => client.IsControlLaneClosed;
    internal Guid Generation => client.Generation;
    internal Task<bool> SupportsExtensionsAsync(CancellationToken ct) => client.SupportsExtensionsAsync(ct);
    internal Task<ExtensionControlResult> StartSessionExtensionAsync(SessionTarget target, ExtensionControl request, CancellationToken ct) =>
        client.StartSessionExtensionAsync(target.Id, target.Epoch, request, ct);
    internal Task<ExtensionControlResult> InvokeSessionExtensionAsync(SessionTarget target, Guid generation,
        string capabilityId, byte[] payload, CancellationToken ct) =>
        client.InvokeSessionExtensionAsync(target.Id, target.Epoch, generation, capabilityId, payload, ct);
    internal Task<ExtensionControlResult> StopSessionExtensionAsync(SessionTarget target, Guid generation, CancellationToken ct) =>
        client.StopSessionExtensionAsync(target.Id, target.Epoch, generation, ct);
    internal Task<SessionInfo> CreateExtensionSessionAsync(ExtensionControl request, int columns, int rows,
        CancellationToken ct, string? domain) => client.SendAsync(new CreateProviderSession(request, columns, rows, domain), ct);
    internal Task<string[]> ShellsAsync(CancellationToken ct) => client.ShellsAsync(ct);
    internal Task<SessionInfo[]> ListAsync(CancellationToken ct) => client.SendAsync(new ListSessions(), ct);
    internal Task<SessionInfo> CreateAsync(string shell, int columns, int rows, CancellationToken ct) =>
        client.SendAsync(new CreateShell(shell, columns, rows), ct);

    internal Task<SessionInfo> CreateSshAsync(SshDestination destination, int columns, int rows, string? domain,
        CancellationToken ct) => client.CreateSshAsync(destination, columns, rows, domain, ct);
    private HashSet<string>? advertisedDomains;

    internal async Task<SessionInfo> CreateInDomainAsync(string shell, int columns, int rows, string domain, CancellationToken ct)
    {
        await RequireDomainAsync(domain, ct);
        return await client.SendAsync(new CreateDomainShell(shell, columns, rows, domain), ct);
    }

    internal async Task<SessionInfo> CreateInFolderAsync(string shell, int columns, int rows, string folder, string? domain,
        CancellationToken ct)
    {
        if (domain is not null) await RequireDomainAsync(domain, ct);
        return await client.SendAsync(new CreateFolderShell(shell, columns, rows, folder, domain), ct);
    }

    private async Task RequireDomainAsync(string domain, CancellationToken ct)
    {
        if (advertisedDomains?.Contains(domain) != true) await ReadDomainsAsync(ct);
        if (advertisedDomains?.Contains(domain) != true) throw new InvalidOperationException(SessionErrorCodes.UnknownDomain);
    }

    internal async Task<TerminalDomainsSnapshot> ReadDomainsAsync(CancellationToken ct)
    {
        var snapshot = await client.SendAsync(new ListAdmissionDomains(), ct);
        advertisedDomains = snapshot.Domains.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        return snapshot;
    }
    internal Task<TerminalDomainsSnapshot> SetDomainLimitAsync(Guid id, long epoch, string domain, int slots, CancellationToken ct) =>
        client.SendAsync(new SetDomainSlotLimit(id, epoch, domain, slots), ct);

    internal Task<SessionInfo> CreateCliAsync(CliLaunchRequest launch, int columns, int rows, string? domain,
        CancellationToken ct) => client.SendAsync(new CreateCliSession(launch, columns, rows, domain), ct);

    private bool? agents;

    // A host does not gain or lose agent support while it runs.
    internal async Task<bool> SupportsAgentsAsync(CancellationToken ct) => agents ??= await client.SupportsAgentsAsync(ct);

    internal async Task<SessionInfo> CreateAgentAsync(CreateAgentSession request, CancellationToken ct)
    {
        if (request.Domain is not null) await RequireDomainAsync(request.Domain, ct);
        return await client.SendAsync(request, ct);
    }

    internal async Task<SessionInfo> CreateAgentShellAsync(CreateAgentShell request, CancellationToken ct)
    {
        if (request.Domain is not null) await RequireDomainAsync(request.Domain, ct);
        return await client.SendAsync(request, ct);
    }

    internal Task<SessionProfile[]> ListSessionProfilesAsync(CancellationToken ct) =>
        client.SendAsync(new ListSessionProfiles(), ct);

    internal Task<SessionProgram[]> ListSessionProgramsAsync(CancellationToken ct) =>
        client.SendAsync(new ListSessionPrograms(), ct);

    internal Task<SessionInfo> AttachAsync(Guid id, CancellationToken ct) => client.SendAsync(new AttachSession(id), ct);
    internal Task<SessionInfo> ClaimAsync(Guid id, long epoch, CancellationToken ct) => client.SendAsync(new ClaimSession(id, epoch), ct);
    internal Task<SessionInfo> TakeAsync(Guid id, long epoch, CancellationToken ct) => client.SendAsync(new TakeSession(id, epoch), ct);
    private bool polling;
    private bool unsignalled;

    internal Task<TerminalHistoryPage?> ReadHistoryAsync(Guid id, long epoch, long offset, int before, CancellationToken ct) =>
        client.ReadHistoryAsync(id, epoch, offset, before, TerminalHistoryPage.Limit, ct);

    internal Task<TerminalPrompts> ReadPromptsAsync(Guid id, CancellationToken ct) =>
        client.SendAsync(new ReadSessionPrompts(id), ct);

    // Signal reads serve every shell, SSH included. An older host is asked once, then read as before.
    private async Task<View?> FollowSignalsAsync(Guid id, long after, CancellationToken ct)
    {
        if (unsignalled) return null;
        try { return await client.FollowSignalsAsync(id, after, ct); }
        catch (InvalidOperationException failure) when (failure.Message is SessionErrorCodes.UnknownOp or SessionErrorCodes.WrongChannel)
        {
            unsignalled = true;
            return null;
        }
    }

    internal async Task<View> ReadAsync(Guid id, long after, CancellationToken ct)
    {
        if (await FollowSignalsAsync(id, after, ct) is { } view) return view;
        if (!polling)
        {
            try { return await client.FollowAsync(id, after, ct); }
            catch (InvalidOperationException failure) when (failure.Message is SessionErrorCodes.UnknownOp or SessionErrorCodes.WrongChannel)
            {
                polling = true;
            }
        }
        // Earlier v1 owners only expose 'read'. Never retry a mutation here.
        if (after >= 0) await Task.Delay(30, ct);
        return await client.ReadAsync(id, after, ct);
    }

    internal async Task<View> ReadSshAsync(Guid id, long after, CancellationToken ct)
    {
        if (await FollowSignalsAsync(id, after, ct) is { } view) return view;
        if (!polling)
        {
            try { return await client.FollowSshAsync(id, after, ct); }
            catch (InvalidOperationException failure) when (failure.Message is SessionErrorCodes.UnknownOp or SessionErrorCodes.WrongChannel)
            {
                polling = true;
            }
        }
        if (after >= 0) await Task.Delay(30, ct);
        return await client.ReadSshAsync(id, after, ct);
    }
    internal Task WriteAsync(Guid id, long epoch, string text, CancellationToken ct) =>
        client.WriteAsync(id, epoch, text, ct);
    internal Task ResizeAsync(Guid id, long epoch, int columns, int rows, CancellationToken ct) =>
        client.ResizeAsync(id, epoch, columns, rows, ct);
    internal async Task<TerminalResourceSnapshot> ReadResourcesAsync(Guid id, CancellationToken ct)
    {
        try { return await client.SendAsync(new ReadSessionResources(id), ct); }
        catch (InvalidOperationException failure) when (failure.Message == SessionErrorCodes.UnknownOp)
        {
            return TerminalResourceSnapshot.Unsupported;
        }
    }

    internal Task<TerminalResourceSnapshot> SetCpuLimitAsync(Guid id, long epoch, int basisPoints, CancellationToken ct) =>
        client.SendAsync(new SetSessionCpuLimit(id, epoch, basisPoints), ct);

    internal Task DetachAsync(Guid id, CancellationToken ct) => client.SendAsync(new DetachSession(id), ct);
    internal Task CloseAsync(Guid id, long epoch, CancellationToken ct) => client.SendAsync(new CloseSession(id, epoch), ct);
    public ValueTask DisposeAsync() => client.DisposeAsync();
}
