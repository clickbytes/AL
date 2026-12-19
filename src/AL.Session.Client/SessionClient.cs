using AL.Session.Contracts;
using AL.Session.Transport;

namespace AL.Session.Client;

public sealed class SessionClient : IAsyncDisposable
{
    private readonly Lane control;
    private readonly Lane data;
    private readonly Guid client;
    public int OwnerProcessId => control.Owner.Pid;
    public long OwnerStartedUtcTicks => control.Owner.Start;
    public Guid Generation { get; }

    private SessionClient(Lane control, Lane data, Reply hello)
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

        return await OwnerConnection.OpenAsync(Present, () => HostLauncher.Start(setup),
            token => PairAsync(setup, token), ct);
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

    public async Task<TerminalResourceSnapshot> ReadResourcesAsync(Guid id, CancellationToken ct) =>
        (await control.CallAsync(New("resources", id), ct)).Resources ?? throw new InvalidDataException("missing_resources");

    public async Task<TerminalResourceSnapshot> SetCpuLimitAsync(Guid id, long epoch, int basisPoints, CancellationToken ct) =>
        (await control.CallAsync(New("resources.cpu", id, epoch) with
        {
            Text = basisPoints.ToString(System.Globalization.CultureInfo.InvariantCulture)
        }, ct)).Resources ?? throw new InvalidDataException("missing_resources");

    public async Task<SessionInfo[]> ListAsync(CancellationToken ct) =>
        (await control.CallAsync(New("list"), ct)).Sessions ?? throw new InvalidDataException("missing_list");

    public async Task<SessionInfo> CreateAsync(string shell, int columns, int rows, CancellationToken ct) =>
        Info(await control.CallAsync(New("create") with { Text = shell, Columns = columns, Rows = rows }, ct));

    public async Task<SessionInfo> CreateInDomainAsync(string shell, int columns, int rows, string domain, CancellationToken ct) =>
        Info(await control.CallAsync(New("create.domain") with { Text = shell, Columns = columns, Rows = rows, Domain = domain }, ct));

    public async Task<SessionInfo> CreateInFolderAsync(string shell, int columns, int rows, string folder, string? domain,
        CancellationToken ct) => Info(await control.CallAsync(New("create.folder") with
        {
            Text = shell, Columns = columns, Rows = rows, WorkingDirectory = folder, Domain = domain
        }, ct));

    public async Task<TerminalDomainsSnapshot> ReadDomainsAsync(CancellationToken ct) =>
        Domains(await control.CallAsync(New("domains"), ct));

    public async Task<TerminalDomainsSnapshot> SetDomainLimitAsync(Guid id, long epoch, string domain, int slots, CancellationToken ct) =>
        Domains(await control.CallAsync(New("domains.limit", id, epoch) with
        {
            Domain = domain, Text = slots.ToString(System.Globalization.CultureInfo.InvariantCulture)
        }, ct));

    private static TerminalDomainsSnapshot Domains(Reply reply) =>
        reply is { Domains: { } entries, RootSlotLimit: int limit, RootReservedSlots: int reserved }
            ? new(limit, reserved, entries) : throw new InvalidDataException("missing_domains");

    public async Task<SessionInfo> CreateCliAsync(CliLaunchRequest launch, int columns, int rows, string? domain,
        CancellationToken ct)
    {
        Reply capability;
        try { capability = await control.CallAsync(New("cli.capabilities"), ct); }
        catch (InvalidOperationException failure) when (failure.Message is "unknown_op" or "invalid_session")
        {
            throw new InvalidOperationException("cli_unavailable", failure);
        }
        if (capability.CliVersion != 1) throw new InvalidOperationException("cli_unavailable");
        return Info(await control.CallAsync(New("create.cli") with
        {
            Cli = launch, Domain = domain, Columns = columns, Rows = rows
        }, ct));
    }

    public Task<bool> SupportsExtensionsAsync(CancellationToken ct) =>
        SupportsExtensionFeatureAsync("extensions.capabilities", ct);

    public Task<bool> SupportsExtensionProvidersAsync(CancellationToken ct) =>
        SupportsExtensionFeatureAsync("extensions.providers", ct);

    public async Task<SessionInfo> CreateExtensionSessionAsync(ExtensionControl request, int columns, int rows,
        CancellationToken ct, string? domain = null)
    {
        if (!await SupportsExtensionProvidersAsync(ct)) throw new InvalidOperationException("extension_provider_unavailable");
        return Info(await control.CallAsync(New("create.extension") with
        {
            Extension = request, Domain = domain, Columns = columns, Rows = rows
        }, ct));
    }

    private async Task<bool> SupportsExtensionFeatureAsync(string operation, CancellationToken ct)
    {
        try
        {
            return (await control.CallAsync(New(operation), ct)).Extension?.Version == 1;
        }
        catch (InvalidOperationException failure) when (failure.Message is "unknown_op" or "invalid_session"
            or "extension_provider_unavailable")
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

    public async Task<SessionInfo> AttachAsync(Guid id, CancellationToken ct) =>
        Info(await control.CallAsync(New("attach", id), ct));

    public async Task<SessionInfo> TakeAsync(Guid id, long epoch, CancellationToken ct) =>
        Info(await control.CallAsync(New("take", id, epoch), ct));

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

    public Task WriteAsync(Guid id, long epoch, string text, CancellationToken ct) =>
        control.CallAsync(New("write", id, epoch) with { Text = text }, ct);

    public Task ResizeAsync(Guid id, long epoch, int columns, int rows, CancellationToken ct) =>
        control.CallAsync(New("resize", id, epoch) with { Columns = columns, Rows = rows }, ct);

    public Task DetachAsync(Guid id, CancellationToken ct) => control.CallAsync(New("detach", id), ct);

    public Task CloseAsync(Guid id, long epoch, CancellationToken ct) =>
        control.CallAsync(New("close", id, epoch), ct);

    public ValueTask DisposeAsync()
    {
        control.Dispose();
        data.Dispose();
        return ValueTask.CompletedTask;
    }
}
