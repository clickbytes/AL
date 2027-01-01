using AL.Discovery;
using AL.Extensions;
using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed partial class SessionController : IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim operations = new(1, 1);
    private readonly SessionListPolling polling;
    private readonly SessionConnection host;
    private Connection? connection => host.Current;
    private Connection Owner => connection ?? throw new InvalidOperationException("The session host is unavailable.");
    private readonly SessionResourceAccess resources;
    private Task? disposal;
    private readonly SessionOutputFollower output;
    private int pendingInputs;
    private long activation;
    private readonly AttachmentState state = new();

    public SessionController() : this(new SessionConnection(Connection.OpenAsync)) { }

    internal SessionController(SessionConnection host)
    {
        this.host = host;
        output = new SessionOutputFollower(host, state, () => Changed?.Invoke(), () => OutputChanged?.Invoke(),
            SetMessage, Report, ResetAttachment, (active, error) =>
                RunAsync(_ => active == connection ? LostAsync(error) : Task.CompletedTask), OnTerminalEndedAsync);
        polling = new SessionListPolling(RefreshListAsync);
        resources = new SessionResourceAccess(() => connection, () => ActiveWriter, () => Current?.Id,
            () => Busy, operations, lifetime.Token, LostAsync);
    }

    public SessionInfo? Current => state.Current;
    /// <summary>Something that the window says, not only the pane of this terminal.</summary>
    internal event SessionReport? Reported;
    /// <summary>The last failure that was reported while there was no connection.</summary>
    internal string? ConnectionFailure { get; private set; }

    public TerminalFrame? Frame => state.Frame;
    internal TerminalSignals Signals => state.Signals;
    public bool CanWrite => !lifetime.IsCancellationRequested && state.Ready;
    public IReadOnlyList<SessionInfo> Sessions { get; private set; } = [];
    /// <summary>The shells of the host by their plain names.</summary>
    public IReadOnlyList<string> Shells { get; private set; } = [];
    private IReadOnlyList<string> hostShells = [];
    public bool Connected => !lifetime.IsCancellationRequested && connection is not null;
    internal long Activation => activation;
    internal Guid Generation => connection?.Generation ?? default;
    internal int OwnerProcessId => connection?.OwnerProcessId ?? 0;
    public bool Busy { get; private set; }
    internal enum InputOperation { None, Connecting, Attaching, CheckingControl, TakingControl }
    internal InputOperation PendingInputOperation { get; private set; }
    internal bool Reconnecting { get; private set; }
    internal int PendingInputs => pendingInputs;
    public string Message { get; private set; } = "Connecting to session host…";
    public event Action? Changed;
    // Subsequent output for the same ready attachment only invalidates the terminal surface.
    internal event Action? OutputChanged;

    public Task StartAsync() => CommandAsync(ConnectAsync, InputOperation.Connecting);

    private async Task ConnectAsync(CancellationToken token)
    {
        if (Connected) return;
        (hostShells, Sessions) = await host.OpenAsync(token);
        Shells = ShellSelection.Listed(hostShells);
        SetMessage(Shells.Count == 0 ? "No supported shell found" : "Ready");
        polling.Start();
    }

    public Task<SessionInfo?> CreateAsync(string shell, (int Columns, int Rows) grid, bool keepTabs = false) =>
        LaunchShellAsync(shell, grid, (owner, name, token) => owner.CreateAsync(name, grid.Columns, grid.Rows, token),
            !keepTabs);

    public Task<SessionInfo?> CreateSshAsync(SshDestination destination, (int Columns, int Rows) grid,
        string? domain = null, bool keepTabs = false) =>
        LaunchAsync(grid, (owner, token) => owner.CreateSshAsync(destination, grid.Columns, grid.Rows, domain, token), !keepTabs);

    public Task<SessionInfo?> CreateInDomainAsync(string shell, (int Columns, int Rows) grid, string domain) =>
        LaunchShellAsync(shell, grid, (owner, name, token) =>
            owner.CreateInDomainAsync(name, grid.Columns, grid.Rows, domain, token));

    public Task<SessionInfo?> CreateInFolderAsync(string shell, (int Columns, int Rows) grid, string folder,
        string? domain) => LaunchShellAsync(shell, grid, (owner, name, token) =>
            owner.CreateInFolderAsync(name, grid.Columns, grid.Rows, folder, domain, token));

    public Task<TerminalDomainsSnapshot> ReadDomainsAsync(CancellationToken ct) => resources.ReadDomainsAsync(ct);

    public Task<TerminalDomainsSnapshot> SetDomainLimitAsync(SessionTarget target, string domain, int slots, CancellationToken ct) =>
        resources.SetDomainLimitAsync(target, domain, slots, ct);

    public Task<SessionInfo?> CreateCliAsync(CliApproval approval, string[] arguments, string workingDirectory,
        (int Columns, int Rows) grid, string? domain = null) =>
        LaunchAsync(grid, (owner, token) => owner.CreateCliAsync(SessionLaunchRequests.Cli(approval, arguments, workingDirectory),
            grid.Columns, grid.Rows, domain, token));

    internal Task<SessionInfo?> CreateAgentAsync(Guid profileId, CliApproval approval, AgentStartMode start,
        string? conversationId, string workingDirectory, (int Columns, int Rows) grid, string? domain = null) =>
        LaunchAsync(grid, (owner, token) => owner.CreateAgentAsync(new CreateAgentSession(profileId,
            SessionLaunchRequests.Agent(approval, workingDirectory), start, grid.Columns, grid.Rows, conversationId, domain),
            token), shellCpu: false);

    internal Task<SessionInfo?> CreateAgentShellAsync(Guid profileId, string shell, string? workingDirectory,
        (int Columns, int Rows) grid, string? domain = null) =>
        // The host never loads the user's startup files for an account, so they are not asked for.
        LaunchAsync(grid, (owner, token) => owner.CreateAgentShellAsync(
            new CreateAgentShell(profileId, shell, grid.Columns, grid.Rows, workingDirectory, domain), token),
            shellCpu: false);

    // Every built-in shell without an account starts here, so the user's startup files are chosen in one place.
    private Task<SessionInfo?> LaunchShellAsync(string shell, (int Columns, int Rows) grid,
        Func<Connection, string, CancellationToken, Task<SessionInfo>> create, bool detach = false) =>
        LaunchAsync(grid, async (owner, token) =>
        {
            var userProfile = (await ReadPreferencesAsync(token)).LoadShellProfile;
            return await create(owner, ShellSelection.Request(shell, userProfile, hostShells), token);
        }, detach);

    // Kept until the launch ends, so that the messages of the attachment do not replace it.
    private string? preferencesProblem;

    private async Task<DesktopPreferences> ReadPreferencesAsync(CancellationToken token)
    {
        var (preferences, problem) = await Task.Run(() => DesktopPreferencesStore.Open().ReadForStart(), token);
        preferencesProblem ??= problem;
        return preferences;
    }

    /// <summary>Receives the accounts of live sessions with each session list. Set it for one controller per window.</summary>
    internal Action<IReadOnlyList<SessionProfile>>? ProfilesReported { get; set; }
    private bool profileReadFailed;

    /// <summary>
    /// Receives the program states with each session list, or null once they are unknown.
    /// Set it for one controller per window.
    /// </summary>
    internal Action<IReadOnlyList<SessionProgram>?>? ProgramsReported { get; set; }
    // A few failed reads keep the last states. After that they are too old to show.
    private const int ToleratedProgramFailures = 2;
    private int programFailures;

    /// <summary>Like <see cref="ReadSessionProfilesAsync"/>, but null when the host could not be asked.</summary>
    internal async Task<IReadOnlyList<SessionProfile>?> TryReadSessionProfilesAsync()
    {
        IReadOnlyList<SessionProfile>? profiles = null;
        await RunAsync(async token => profiles = connection is { } owner ? await owner.ListSessionProfilesAsync(token) : null);
        return profiles;
    }

    /// <summary>The profile of each live agent terminal. Empty without a connection.</summary>
    internal async Task<IReadOnlyList<SessionProfile>> ReadSessionProfilesAsync()
    {
        IReadOnlyList<SessionProfile> profiles = [];
        await RunAsync(async token => profiles = connection is { } owner ? await owner.ListSessionProfilesAsync(token) : []);
        return profiles;
    }

    internal async Task<SessionInfo?> CreateExtensionSessionAsync(ExtensionPackage package, string provider,
        IReadOnlySet<string> permissions, (int Columns, int Rows) grid, string? domain)
    {
        ExtensionHostService.RequireEnabled();
        if (!Connected || Busy) throw new InvalidOperationException("The session host is unavailable.");
        var request = ExtensionHostService.Approve(package, permissions, provider);
        return await LaunchAsync(grid, (owner, token) =>
            owner.CreateExtensionSessionAsync(request, grid.Columns, grid.Rows, token, domain));
    }

    private async Task<SessionInfo?> LaunchAsync((int Columns, int Rows) grid,
        Func<Connection, CancellationToken, Task<SessionInfo>> create, bool detach = false, bool shellCpu = true)
    {
        var owner = connection;
        SessionInfo? created = null;
        await CommandAsync(async token =>
        {
            if (owner is null || owner != connection)
                throw new InvalidOperationException("The session host is unavailable.");
            preferencesProblem = null;
            var preferences = await ReadPreferencesAsync(token);
            var defaultCpu = preferences.DefaultTerminalCpuBasisPoints;
            owner.ScrollbackLines = preferences.ScrollbackLines;
            if (detach) await DetachCoreAsync(token);
            var session = await create(owner, token);
            token.ThrowIfCancellationRequested();
            created = session;
            Attach(session);
            state.Size = grid;
            await ListAsync(token);
            // The CPU preference is for ordinary terminals. Agent terminals keep their own cap.
            if (shellCpu && session.CanWrite && defaultCpu != TerminalResourceSnapshot.DefaultCpuBasisPoints)
                await UnlessEndedAsync(owner, session.Id, async () =>
                {
                    var existing = await owner.ReadResourcesAsync(session.Id, token);
                    if (defaultCpu != SessionCpuLimit.Confirmed(existing))
                        SessionCpuLimit.Confirmed(await owner.SetLimitsAsync(session.Id, session.Epoch,
                            existing.RequestedLimits with { CpuBasisPoints = defaultCpu }, token));
                }, token);
            if (preferencesProblem is not null) Report(preferencesProblem, NoticeSeverity.Warning);
        });
        return created;
    }

    public Task AttachAsync(Guid id, bool keepTabs = false, Guid? expectedGeneration = null) => CommandAsync(async token =>
    {
        if (expectedGeneration is Guid generation && Generation != generation)
        {
            Report("The saved terminal belongs to another host.", NoticeSeverity.Warning);
            return;
        }
        if (Current?.Id == id)
            return;
        if (!keepTabs) await DetachCoreAsync(token);
        var owner = Owner;
        await UnlessEndedAsync(owner, id, async () => Attach(await owner.AttachAsync(id, token)), token);
    }, InputOperation.Attaching);

    public Task TakeAsync() => RequestControlAsync(false);
    internal Task ClaimIfFreeAsync() => Current is { Exited: false, CanWrite: false }
        ? RequestControlAsync(true) : Task.CompletedTask;

    private Task RequestControlAsync(bool onlyIfFree)
    {
        if (Current is not { Exited: false, CanWrite: false } session || connection is not { } owner)
            return Task.CompletedTask;
        var revision = activation;
        return CommandAsync(async token =>
        {
            if (activation != revision || connection != owner || Current is not { Exited: false, CanWrite: false } live ||
                live.Id != session.Id || (!onlyIfFree && live.Epoch != session.Epoch)) return;
            await UnlessEndedAsync(owner, live.Id, async () =>
            {
                var view = await SessionControl.RequestAsync(owner, live, onlyIfFree, token);
                if (!token.IsCancellationRequested && activation == revision && connection == owner &&
                    view is not null && state.Apply(view))
                    SetMessage(CanWrite ? "You can type now" : "Another window has control. This pane is read-only.");
            }, token);
        }, onlyIfFree ? InputOperation.CheckingControl : InputOperation.TakingControl);
    }

    public Task DetachAsync() => CommandAsync(DetachCoreAsync);

    public Task DetachAsync(Guid id) => CommandAsync(async token =>
    {
        if (Current?.Id == id)
            await DetachCoreAsync(token);
        else
            await LeaveAsync(Owner, id, token);
    });

    public Task CloseAsync(Guid id, long epoch) => CommandAsync(async token =>
    {
        if (Current is { CanWrite: true, Exited: false } session && session.Id == id && session.Epoch == epoch)
        {
            await Owner.CloseAsync(id, epoch, token);
            ResetAttachment();
            await ListAsync(token);
            SetMessage("Terminal ended");
        }
    });

    public SessionTarget? ActiveWriter => CanWrite && Current is { } session
        ? new SessionTarget(session.Id, session.Epoch, activation) : null;

    internal SessionExtensionBinding? CaptureExtensionTarget() =>
        ActiveWriter is { } target && connection is { } owner && Current is { } session
            ? new(this, owner, target, session.Shell, session.ProcessId)
            : null;

    internal bool HasExtensionTarget(SessionExtensionBinding binding, bool foreground)
    {
        if (binding.Controller != this || lifetime.IsCancellationRequested) return false;
        if (foreground) return binding.IsForeground(connection, ActiveWriter);
        // A tab switch can retain the original membership. Cleanup uses only that lease.
        return binding.CanStop(connection, Current);
    }

    internal async Task<ExtensionControlResult> RunExtensionAsync(SessionExtensionBinding binding, bool foreground,
        Func<CancellationToken, Task<ExtensionControlResult>> action, CancellationToken ct)
    {
        if (!HasExtensionTarget(binding, foreground)) throw new ExtensionTargetUnavailableException();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, ct);
        await operations.WaitAsync(request.Token);
        try
        {
            if (!HasExtensionTarget(binding, foreground)) throw new ExtensionTargetUnavailableException();
            return await action(request.Token);
        }
        catch (Exception failure) when (SessionCallFailure.Classify(failure, lifetime.Token, ct,
            connection?.IsControlLaneClosed == true) == SessionCallFailureKind.ConnectionLost)
        {
            await LostAsync(failure);
            throw;
        }
        finally { operations.Release(); }
    }

    public Task WriteAsync(string text, Guid id, long epoch) =>
        ActiveWriter is { } target && target.Id == id && target.Epoch == epoch
            ? WriteAsync(text, target) : Task.CompletedTask;

    public async Task<bool> WriteAsync(string text, SessionTarget target)
    {
        if (ActiveWriter != target) return false;
        if (pendingInputs >= 64)
        {
            Report("Input queue full", NoticeSeverity.Warning);
            return false;
        }
        pendingInputs++;
        var acknowledged = false;
        try
        {
            await RunAsync(async token =>
            {
                if (ActiveWriter == target)
                {
                    var owner = Owner;
                    await UnlessEndedAsync(owner, target.Id, async () =>
                    {
                        await owner.WriteAsync(target.Id, target.Epoch, text, token);
                        acknowledged = true;
                    }, token);
                }
            });
            return acknowledged;
        }
        finally
        {
            pendingInputs--;
        }
    }

    public Task ResizeAsync((int Columns, int Rows) grid) =>
        ActiveWriter is { } target ? ResizeAsync(grid, target) : Task.CompletedTask;

    public Task ResizeAsync((int Columns, int Rows) grid, SessionTarget target, Func<bool>? stillCurrent = null)
    {
        if (ActiveWriter != target)
            return Task.CompletedTask;
        return RunAsync(async token =>
        {
            if (ActiveWriter != target || state.Size == grid || stillCurrent?.Invoke() == false)
                return;
            var owner = Owner;
            await UnlessEndedAsync(owner, target.Id, async () =>
            {
                await owner.ResizeAsync(target.Id, target.Epoch, grid.Columns, grid.Rows, token);
                if (ActiveWriter == target) state.Size = grid;
            }, token);
        });
    }

    public Task<TerminalResourceSnapshot> ReadResourcesAsync(Guid id, SessionTarget? writer,
        int? basisPoints, CancellationToken cancellation) => DevReadingOutage.IsActive
            ? Task.FromException<TerminalResourceSnapshot>(new InvalidOperationException("Resource reading unavailable (injected)."))
            : resources.ReadResourcesAsync(id, writer, basisPoints, cancellation);

    /// <summary>Reads a terminal that this connection does not hold.</summary>
    internal Task<TerminalResourceSnapshot> SampleResourcesAsync(Guid id, CancellationToken cancellation) =>
        DevReadingOutage.IsActive
            ? Task.FromException<TerminalResourceSnapshot>(new InvalidOperationException("Resource reading unavailable (injected)."))
            : resources.SampleAsync(id, cancellation);

    // Developer-mode fault injection (Dev/Chaos). Both hooks are inert until a dev command uses them.
    internal ChaosFault DevReadingOutage { get; } = new();

    // Runs the real connection-loss path, including a fresh attachment on the same host.
    internal Task DevSimulateLossAsync() =>
        RunAsync(_ => LostAsync(new IOException("Connection lost (injected by developer mode).")));

    internal Task<SessionHostInventory?> ReadSessionHostInventoryAsync(CancellationToken cancellation) =>
        resources.ReadSessionHostInventoryAsync(cancellation);

    internal Task<TerminalResourceSnapshot> BudgetCpuAsync(Guid generation, Guid id, long epoch,
        int? basisPoints, Func<bool> stillCurrent, CancellationToken cancellation, CpuBudgetChange? change = null) =>
        resources.BudgetCpuAsync(generation, id, epoch, basisPoints, stillCurrent, cancellation, change);

    internal async Task RefreshListAsync()
    {
        if (connection is not null && operations.CurrentCount != 0)
            await RunAsync(ListAsync);
    }

    private async Task ListAsync(CancellationToken token)
    {
        var owner = Owner;
        var sessions = await owner.ListAsync(token);
        // The host may forget the attached terminal before its reader has handled that, and why, it ended.
        if (Current is { } attached && sessions.All(session => session.Id != attached.Id))
            sessions = [.. sessions, attached];
        if (!sessions.SequenceEqual(Sessions))
        {
            Sessions = sessions;
            Changed?.Invoke();
        }
        await ReportProfilesAsync(owner, token);
        await ReportProgramsAsync(owner, token);
    }

    private async Task ReportProgramsAsync(Connection owner, CancellationToken token)
    {
        if (ProgramsReported is not { } report) return;
        try
        {
            var programs = await owner.ListSessionProgramsAsync(token);
            token.ThrowIfCancellationRequested();
            programFailures = 0;
            report(programs);
        }
        catch (Exception failure) when (!token.IsCancellationRequested)
        {
            if (programFailures == 0) UiFailureReporter.Record(failure, "Agent states of sessions");
            if (++programFailures > ToleratedProgramFailures) report(null);
        }
    }

    // The accounts only label the list, so a failed read leaves the list and its message as they are.
    private async Task ReportProfilesAsync(Connection owner, CancellationToken token)
    {
        if (ProfilesReported is not { } report) return;
        try
        {
            report(await owner.ListSessionProfilesAsync(token));
            profileReadFailed = false;
        }
        catch (Exception failure) when (!token.IsCancellationRequested)
        {
            if (!profileReadFailed) UiFailureReporter.Record(failure, "Agent accounts of sessions");
            profileReadFailed = true;
        }
    }

    private async Task DetachCoreAsync(CancellationToken token)
    {
        if (Current is not { } session)
            return;
        await LeaveAsync(Owner, session.Id, token);
        ResetAttachment();
        SetMessage("The terminal keeps running in background.");
    }

    private void Attach(SessionInfo session)
    {
        ResetAttachment();
        state.Reset(session);
        output.Start(lifetime.Token);
        SetMessage(session.CanWrite ? "You can type now" : "Read-only");
    }

    private void ResetAttachment()
    {
        activation++;
        state.Reset();
        Changed?.Invoke();
    }

    private async Task CommandAsync(Func<CancellationToken, Task> action, InputOperation operation = InputOperation.None)
    {
        if (Busy || lifetime.IsCancellationRequested)
            return;
        PendingInputOperation = operation;
        Busy = true;
        Changed?.Invoke();
        try
        {
            await RunAsync(action);
        }
        finally
        {
            PendingInputOperation = InputOperation.None;
            Busy = false;
            Changed?.Invoke();
        }
    }

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (lifetime.IsCancellationRequested) return;
        try
        {
            await operations.WaitAsync(lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        try
        {
            await action(lifetime.Token);
        }
        catch (Exception failure)
        {
            switch (SessionCallFailure.Classify(failure, lifetime.Token))
            {
                case SessionCallFailureKind.Cancelled:
                    break;
                case SessionCallFailureKind.ConnectionLost:
                    await LostAsync(failure);
                    break;
                case SessionCallFailureKind.Protocol:
                    var code = ((SessionProtocolException)failure).Code;
                    Report(SessionFailure.DescribeProtocol(code), NoticeSeverity.Failure,
                        code == SessionErrorCodes.SessionLimit);
                    break;
                default:
                    if (failure is InvalidOperationException known)
                        Report(SessionFailure.Describe(known.Message), NoticeSeverity.Failure,
                            known.Message == SessionErrorCodes.SessionLimit);
                    else
                        UiFailureReporter.Report(failure, "Session operation");
                    break;
            }
        }
        finally
        {
            operations.Release();
        }
    }

    private async Task LostAsync(Exception exception)
    {
        var previous = Current;
        var generation = Generation;
        polling.Stop();
        var lost = host.Disconnect();
        ProgramsReported?.Invoke(null);
        Sessions = [];
        Shells = [];
        hostShells = [];
        ResetAttachment();
        UiFailureReporter.Record(exception, "Session connection", "The session channel stopped responding.");
        SetMessage("Connection ended");
        if (lost is null)
        {
            Tell("Connection ended. Use Reconnect to try again.", NoticeSeverity.Failure);
            return;
        }
        try { await lost.DisposeAsync(); }
        catch (Exception failure) { UiFailureReporter.Record(failure, "Session connection cleanup"); }
        if (lifetime.IsCancellationRequested) return;
        try
        {
            Reconnecting = true;
            Changed?.Invoke();
            await ConnectAsync(lifetime.Token);
            if (previous is { Exited: false } && generation != Guid.Empty && Generation == generation)
                await ReattachAsync(previous, lifetime.Token);
            Report("Reconnected to the session host", NoticeSeverity.Success);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception failure)
        {
            UiFailureReporter.Record(failure, "Session reconnect");
            Report(failure is SessionProtocolException refusal
                ? SessionFailure.DescribeProtocol(refusal.Code)
                : "Connection ended. Use Reconnect to try again.", NoticeSeverity.Failure);
        }
        finally
        {
            Reconnecting = false;
            Changed?.Invoke();
        }
    }

    // Called under the operation gate. Never replay the operation that lost its connection.
    private async Task ReattachAsync(SessionInfo previous, CancellationToken token)
    {
        if (!Sessions.Any(SameProcess)) return;
        var owner = Owner;
        await UnlessEndedAsync(owner, previous.Id, async () =>
        {
            var attached = await owner.AttachAsync(previous.Id, token);
            if (!SameProcess(attached)) return;
            Attach(attached);
            if (!previous.CanWrite || attached.CanWrite) return;
            var revision = activation;
            var view = await SessionControl.RequestAsync(owner, attached, onlyIfFree: true, token);
            if (token.IsCancellationRequested || activation != revision || owner != connection) return;
            if (view is not null && state.Apply(view)) Changed?.Invoke();
            if (Current is { CanWrite: false, Exited: false })
                RestoredControl.WatchRelease(this, revision, attached.Epoch);
        }, token);

        bool SameProcess(SessionInfo live) => !live.Exited && live.Id == previous.Id &&
            live.ProcessId == previous.ProcessId && live.StartedUtcTicks == previous.StartedUtcTicks;
    }

    internal async Task<TerminalHistoryPage?> ReadHistoryAsync(long offset, int before)
    {
        var source = connection;
        var initial = Current;
        var stamp = Activation;
        if (initial is null || source is null || lifetime.IsCancellationRequested) return null;
        bool Valid() => connection == source && Activation == stamp && Current?.Id == initial.Id &&
            Current.Epoch == initial.Epoch;
        TerminalHistoryPage? page = null;
        await RunAsync(async ct =>
        {
            if (!Valid()) return;
            page = await source.ReadHistoryAsync(initial.Id, initial.Epoch, offset, before, ct);
            if (!Valid()) return;
            if (page.Evicted) Report("History changed. Scroll to the bottom and try again.", NoticeSeverity.Warning);
        });
        return Valid() ? page : null;
    }

    /// <summary>Null when this terminal can no longer be asked.</summary>
    internal async Task<TerminalPrompts?> ReadPromptsAsync()
    {
        var source = connection;
        var initial = Current;
        var stamp = Activation;
        if (initial is null || source is null || lifetime.IsCancellationRequested) return null;
        bool Valid() => connection == source && Activation == stamp && Current?.Id == initial.Id;
        TerminalPrompts? prompts = null;
        await RunAsync(async ct =>
        {
            if (Valid()) prompts = await source.ReadPromptsAsync(initial.Id, ct);
        });
        return Valid() ? prompts : null;
    }

    private void SetMessage(string text)
    {
        Message = text;
        Changed?.Invoke();
    }

    /// <summary>Says why a launch on this controller was not tried.</summary>
    internal void Refuse(string reason) => Report(reason, NoticeSeverity.Warning);

    // The message stays for callers that explain a failed call with it, and for a pane without a terminal.
    private void Report(string text, NoticeSeverity severity, bool sessionLimit = false)
    {
        SetMessage(text);
        Tell(text, severity, sessionLimit);
    }

    private void Tell(string text, NoticeSeverity severity, bool sessionLimit = false)
    {
        if (severity == NoticeSeverity.Failure && !Connected) ConnectionFailure = text;
        Reported?.Invoke(text, severity, sessionLimit);
    }

    public ValueTask DisposeAsync()
    {
        ProgramsReported?.Invoke(null);
        return new(disposal ??= CloseConnectionAsync());
    }

    private async Task CloseConnectionAsync()
    {
        polling.Dispose();
        await lifetime.CancelAsync();
        try { await output.Completion; }
        finally
        {
            await operations.WaitAsync();
            try
            {
                state.Reset();
                if (host.Disconnect() is { } owner) await owner.DisposeAsync();
            }
            finally
            {
                operations.Release();
                operations.Dispose();
                lifetime.Dispose();
            }
        }
    }
}
