using AL.Session.Contracts;
using AL.Session.Transport;

namespace AL.Session.Client;

public sealed partial class SessionClient : IAsyncDisposable
{
    private readonly Lane control;
    private readonly Lane data;
    private readonly Guid client;
    public int OwnerProcessId => control.Owner.Pid;
    public long OwnerStartedUtcTicks => control.Owner.Start;
    public bool IsControlLaneClosed => control.IsClosed;
    public Guid Generation { get; }

    internal SessionClient(Lane control, Lane data, Reply hello)
    {
        this.control = control;
        this.data = data;
        client = hello.Client;
        Generation = hello.Generation;
    }

    public static async Task<SessionClient> OpenAsync(CancellationToken ct)
    {
        var setup = new Installation();
        bool Present()
        {
            if (!Mutex.TryOpenExisting(setup.Name, out var existing)) return false;
            existing.Dispose();
            return true;
        }

        try
        {
            return await OwnerConnection.OpenAsync(Present, () => HostLauncher.Start(setup),
                token => PairAsync(setup, token), ct);
        }
        // Connecting fails like any other exchange. A refusal of the host and the caller's cancellation stay.
        catch (Exception failure) when (!ct.IsCancellationRequested && failure is not SessionConnectionException &&
            failure is IOException or TimeoutException or OperationCanceledException)
        {
            throw new SessionConnectionException("The session host could not be reached.", failure);
        }
    }

    private static async Task<SessionClient> PairAsync(Installation setup, CancellationToken ct)
    {
        Lane? control = null, data = null;
        try
        {
            control = await Lane.ConnectAsync(setup, setup.Control, ct);
            var hello = await control.CallAsync(new("hello", Guid.NewGuid(), default, default), ct);
            data = await Lane.ConnectAsync(setup, setup.Data, ct);
            if (data.Owner != control.Owner) throw new IOException("owner_changed");
            var connection = new SessionClient(control, data, hello);
            await data.CallAsync(connection.New("bind"), ct);
            return connection;
        }
        catch
        {
            data?.Dispose();
            control?.Dispose();
            throw;
        }
    }

    private Request New(string op, Guid id = default, long epoch = 0) =>
        new(op, Guid.NewGuid(), Generation, client, id, epoch);

    private static SessionInfo Info(Reply reply) => reply.Info ?? throw new InvalidDataException("missing_session");

    public async Task<string[]> ShellsAsync(CancellationToken ct) =>
        (await control.CallAsync(New("shells"), ct)).Shells ?? throw new InvalidDataException("missing_shells");

    public Task<TerminalResourceSnapshot> ReadResourcesAsync(Guid id, CancellationToken ct) =>
        SendAsync(new ReadSessionResources(id), ct);

    public Task<TerminalResourceSnapshot> SetCpuLimitAsync(Guid id, long epoch, int basisPoints, CancellationToken ct) =>
        SendAsync(new SetSessionCpuLimit(id, epoch, basisPoints), ct);

    public Task<SessionInfo[]> ListAsync(CancellationToken ct) => SendAsync(new ListSessions(), ct);

    public Task<SessionInfo> CreateAsync(string shell, int columns, int rows, CancellationToken ct) =>
        SendAsync(new CreateShell(shell, columns, rows), ct);

    public Task<SessionInfo> CreateSshAsync(SshDestination destination, int columns, int rows, string? domain,
        CancellationToken ct) => SendAsync(new CreateSshSession(destination, columns, rows, domain), ct);

    public Task<SessionInfo> CreateInDomainAsync(string shell, int columns, int rows, string domain, CancellationToken ct) =>
        SendAsync(new CreateDomainShell(shell, columns, rows, domain), ct);

    public Task<SessionInfo> CreateInFolderAsync(string shell, int columns, int rows, string folder, string? domain,
        CancellationToken ct) => SendAsync(new CreateFolderShell(shell, columns, rows, folder, domain), ct);

    public Task<TerminalDomainsSnapshot> ReadDomainsAsync(CancellationToken ct) =>
        SendAsync(new ListAdmissionDomains(), ct);

    public Task<TerminalDomainsSnapshot> SetDomainLimitAsync(Guid id, long epoch, string domain, int slots, CancellationToken ct) =>
        SendAsync(new SetDomainSlotLimit(id, epoch, domain, slots), ct);

    public Task<SessionInfo> CreateCliAsync(CliLaunchRequest launch, int columns, int rows, string? domain,
        CancellationToken ct) => SendAsync(new CreateCliSession(launch, columns, rows, domain), ct);

    public Task<bool> SupportsExtensionsAsync(CancellationToken ct) =>
        SupportsExtensionFeatureAsync("extensions.capabilities", ct);

    public Task<bool> SupportsExtensionProvidersAsync(CancellationToken ct) =>
        SupportsExtensionFeatureAsync("extensions.providers", ct);

    public Task<SessionInfo> CreateExtensionSessionAsync(ExtensionControl request, int columns, int rows,
        CancellationToken ct, string? domain = null) => SendAsync(new CreateProviderSession(request, columns, rows, domain), ct);

    private async Task<bool> SupportsExtensionFeatureAsync(string operation, CancellationToken ct)
    {
        try
        {
            return (await control.CallAsync(New(operation), ct)).Extension?.Version == 1;
        }
        catch (InvalidOperationException failure) when (failure.Message is SessionErrorCodes.UnknownOp or SessionErrorCodes.InvalidSession
            or SessionErrorCodes.ExtensionProviderUnavailable or SessionErrorCodes.ExtensionsDisabled)
        {
            return false;
        }
    }

    public Task<ExtensionControlResult> StartExtensionAsync(ExtensionControl request, CancellationToken ct) =>
        ExtensionAsync("extensions.start", request, ct);

    public Task<ExtensionControlResult> InvokeExtensionAsync(Guid generation, string capabilityId, byte[] payload, CancellationToken ct) =>
        ExtensionAsync("extensions.call", new ExtensionControl(Generation: generation, CapabilityId: capabilityId, Payload: payload), ct);

    public Task<ExtensionControlResult> StopExtensionAsync(Guid generation, CancellationToken ct) =>
        ExtensionAsync("extensions.stop", new ExtensionControl(Generation: generation), ct);

    public Task<ExtensionControlResult> StartSessionExtensionAsync(Guid session, long epoch, ExtensionControl request,
        CancellationToken ct) => SessionExtensionAsync("extensions.start", session, epoch, request, ct);

    public Task<ExtensionControlResult> InvokeSessionExtensionAsync(Guid session, long epoch, Guid generation,
        string capabilityId, byte[] payload, CancellationToken ct) =>
        SessionExtensionAsync("extensions.call", session, epoch,
            new ExtensionControl(Generation: generation, CapabilityId: capabilityId, Payload: payload), ct);

    public Task<ExtensionControlResult> StopSessionExtensionAsync(Guid session, long epoch, Guid generation,
        CancellationToken ct) => SessionExtensionAsync("extensions.stop", session, epoch, new ExtensionControl(Generation: generation), ct);

    private Task<ExtensionControlResult> SessionExtensionAsync(string operation, Guid session, long epoch,
        ExtensionControl request, CancellationToken ct)
    {
        if (session == Guid.Empty) throw new ArgumentException("Expected a live session ID.", nameof(session));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(epoch);
        return ExtensionAsync(operation, request, ct, session, epoch);
    }

    private async Task<ExtensionControlResult> ExtensionAsync(string operation, ExtensionControl request,
        CancellationToken ct, Guid session = default, long epoch = 0) =>
        (await control.CallAsync(New(operation, session, epoch) with { Extension = request }, ct)).Extension
        ?? throw new InvalidDataException("missing_extension_result");

    public Task<SessionInfo> AttachAsync(Guid id, CancellationToken ct) => SendAsync(new AttachSession(id), ct);

    public Task<SessionInfo> ClaimAsync(Guid id, long epoch, CancellationToken ct) => SendAsync(new ClaimSession(id, epoch), ct);

    public Task<SessionInfo> TakeAsync(Guid id, long epoch, CancellationToken ct) => SendAsync(new TakeSession(id, epoch), ct);

    public async Task<TerminalHistoryPage?> ReadHistoryAsync(Guid id, long epoch, long offset, int before, int count,
        CancellationToken ct)
    {
        var cursor = FormattableString.Invariant($"{offset}/{before}/{count}");
        if (!TerminalHistoryPage.TryParse(cursor, out _, out _, out _))
            throw new ArgumentOutOfRangeException(nameof(count));
        Reply reply;
        try
        {
            reply = await control.CallAsync(New(TerminalHistoryPage.Operation, id, epoch) with { Text = cursor }, ct);
        }
        catch (InvalidOperationException failure) when (failure.Message == SessionErrorCodes.UnknownOp)
        {
            return null;
        }
        catch (InvalidOperationException failure) when (failure.Message == SessionErrorCodes.InvalidEpoch)
        {
            // Older v1 hosts validate the epoch before recognizing an unknown operation.
            // Only classify it as unsupported if the requested lease is still current.
            var sessions = await ListAsync(ct);
            if (sessions.Any(session => session.Id == id && session.Epoch == epoch)) return null;
            throw;
        }
        var page = reply.History;
        if (page is null || page.Rows is null || page.Rows.Any(row => row is null) ||
            page.Offset != offset || page.Rows.Length > count ||
            page.Total is < 0 or > TerminalHistoryPage.Capacity || page.First < 0 ||
            page.Rows.Sum(row => row.Length) > TerminalHistoryPage.MaxCharacters ||
            (!page.Evicted && page.Total - before - page.Rows.Length != page.First))
            throw new InvalidDataException("invalid_history_page");
        return page;
    }

    public async Task<View> ReadAsync(Guid id, long after, CancellationToken ct)
    {
        var reply = await data.CallAsync(New("read", id) with { After = after }, ct);
        return new(Info(reply), reply.Frame);
    }

    public async Task<View> FollowAsync(Guid id, long after, CancellationToken ct)
    {
        var reply = await data.CallAsync(New("follow", id) with { After = after }, ct);
        return new(Info(reply), reply.Frame);
    }

    public async Task<View> ReadSshAsync(Guid id, long after, CancellationToken ct)
    {
        var reply = await data.CallAsync(New("read.ssh", id) with { After = after }, ct);
        return new(Info(reply), reply.Frame, reply.EndReason);
    }

    public async Task<View> FollowSshAsync(Guid id, long after, CancellationToken ct)
    {
        var reply = await data.CallAsync(New("follow.ssh", id) with { After = after }, ct);
        return new(Info(reply), reply.Frame, reply.EndReason);
    }

    public Task WriteAsync(Guid id, long epoch, string text, CancellationToken ct) =>
        control.CallAsync(New("write", id, epoch) with { Text = text }, ct);

    public Task ResizeAsync(Guid id, long epoch, int columns, int rows, CancellationToken ct) =>
        control.CallAsync(New("resize", id, epoch) with { Columns = columns, Rows = rows }, ct);

    public Task DetachAsync(Guid id, CancellationToken ct) => SendAsync(new DetachSession(id), ct);

    public Task CloseAsync(Guid id, long epoch, CancellationToken ct) =>
        SendAsync(new CloseSession(id, epoch), ct);

    public ValueTask DisposeAsync()
    {
        control.Dispose();
        data.Dispose();
        return ValueTask.CompletedTask;
    }
}
