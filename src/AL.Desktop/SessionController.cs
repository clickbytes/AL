using AL.Discovery;
using AL.Extensions;
using AL.Session.Contracts;
using Avalonia.Threading;

namespace AL.Desktop;

internal readonly record struct SessionTarget(Guid Id, long Epoch, long Activation);
internal sealed record SessionExtensionBinding(SessionController Controller, Connection Owner, SessionTarget Target,
    string Shell, int ProcessId)
{
    internal bool IsCurrent => Controller.HasExtensionTarget(this, foreground: true);

    internal bool IsForeground(Connection? owner, SessionTarget? writer) =>
        ReferenceEquals(Owner, owner) && writer == Target;

    internal bool CanStop(Connection? owner, SessionInfo? current) =>
        ReferenceEquals(Owner, owner) && (current?.Id != Target.Id ||
            current.Epoch == Target.Epoch && current.CanWrite && !current.Exited);
}

internal sealed class ExtensionTargetUnavailableException() :
    InvalidOperationException("The approved session writer is unavailable. Stop the activation and approve it again.");

internal sealed class SessionController : IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim operations = new(1, 1);
    private readonly DispatcherTimer timer;
    private Connection? connection;
    private Task follow = Task.CompletedTask;
    private int pendingInputs;
    private long activation;
    private readonly AttachmentState state = new();

    public SessionController()
    {
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        timer.Tick += (_, _) => _ = RefreshListAsync();
    }

    public SessionInfo? Current => state.Current;
    public TerminalFrame? Frame => state.Frame;
    public bool CanWrite => state.Ready;
    public IReadOnlyList<SessionInfo> Sessions { get; private set; } = [];
    public IReadOnlyList<string> Shells { get; private set; } = [];
    public bool Connected => connection is not null;
    internal Guid Generation => connection?.Generation ?? default;
    internal int OwnerProcessId => connection?.OwnerProcessId ?? 0;
    internal long OwnerStartedUtcTicks => connection?.OwnerStartedUtcTicks ?? 0;
    public bool Busy { get; private set; }
    internal int PendingInputs => pendingInputs;
    public string Message { get; private set; } = "Connecting to session host…";
    public event Action? Changed;
    // Subsequent output for the same ready attachment only invalidates the terminal surface.
    internal event Action? OutputChanged;

    public Task StartAsync() => CommandAsync(async token =>
    {
        connection = await Connection.OpenAsync(token);
        try { Shells = await connection.ShellsAsync(token); }
        catch (InvalidOperationException e) when (e.Message is "unknown_op" or "invalid_session")
        {
            // Earlier v1 owners only know the two built-in choices.
            Shells = ["powershell", "cmd"];
        }
        await ListAsync(token);
        SetMessage(Shells.Count == 0 ? "No supported shell found" : "Ready");
        timer.Start();
    });

    public Task CreateAsync(string shell, (int Columns, int Rows) grid, bool keepTabs = false) => CommandAsync(async token =>
    {
        if (!keepTabs) await DetachCoreAsync(token);
        Attach(await connection!.CreateAsync(shell, grid.Columns, grid.Rows, token));
        state.Size = grid;
        await ListAsync(token);
    });

    public Task CreateInDomainAsync(string shell, (int Columns, int Rows) grid, string domain) =>
        CommandAsync(async token =>
        {
            Attach(await connection!.CreateInDomainAsync(shell, grid.Columns, grid.Rows, domain, token));
            state.Size = grid;
            await ListAsync(token);
        });

    public Task CreateInFolderAsync(string shell, (int Columns, int Rows) grid, string folder, string? domain) =>
        CommandAsync(async token =>
        {
            Attach(await connection!.CreateInFolderAsync(shell, grid.Columns, grid.Rows, folder, domain, token));
            state.Size = grid;
            await ListAsync(token);
        });

    public async Task<TerminalDomainsSnapshot> ReadDomainsAsync(CancellationToken ct)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, ct);
        await operations.WaitAsync(request.Token);
        try
        {
            if (connection is not { } owner) throw new InvalidOperationException("The session host is unavailable.");
            return await owner.ReadDomainsAsync(request.Token);
        }
        finally { operations.Release(); }
    }

    public async Task<TerminalDomainsSnapshot> SetDomainLimitAsync(SessionTarget target, string domain, int slots, CancellationToken ct)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, ct);
        await operations.WaitAsync(request.Token);
        try
        {
            if (ActiveWriter != target || connection is not { } owner)
                throw new InvalidOperationException("Input control changed. Take control before changing domain capacity.");
            return await owner.SetDomainLimitAsync(target.Id, target.Epoch, domain, slots, request.Token);
        }
        finally { operations.Release(); }
    }

    public Task CreateCliAsync(CliApproval approval, string[] arguments, string workingDirectory,
        (int Columns, int Rows) grid, string? domain = null) => CommandAsync(async token =>
    {
        var candidate = approval.Candidate;
        var identity = approval.Identity;
        var launch = new CliLaunchRequest(candidate.ProviderId, candidate.FullPath, candidate.Source == CliSource.Path,
            candidate.PathIndex, candidate.ExtensionIndex, identity.Size, identity.LastWriteUtc, identity.Sha256,
            arguments, workingDirectory);
        Attach(await connection!.CreateCliAsync(launch, grid.Columns, grid.Rows, domain, token));
        state.Size = grid;
        await ListAsync(token);
    });

    internal async Task<SessionInfo?> CreateExtensionSessionAsync(ExtensionPackage package, string provider,
        IReadOnlySet<string> permissions, (int Columns, int Rows) grid, string? domain)
    {
        if (!Connected || Busy) throw new InvalidOperationException("The session host is unavailable.");
        var request = ExtensionHostService.Approve(package, permissions, provider);
        SessionInfo? created = null;
        await CommandAsync(async token =>
        {
            created = await connection!.CreateExtensionSessionAsync(request, grid.Columns, grid.Rows, token, domain);
            Attach(created);
            state.Size = grid;
            await ListAsync(token);
        });
        return created;
    }

    public Task AttachAsync(Guid id, bool keepTabs = false, Guid? expectedGeneration = null) => CommandAsync(async token =>
    {
        if (expectedGeneration is Guid generation && Generation != generation)
        {
            SetMessage("The saved session owner has changed.");
            return;
        }
        if (Current?.Id == id)
            return;
        if (!keepTabs) await DetachCoreAsync(token);
        Attach(await connection!.AttachAsync(id, token));
    });

    public Task TakeAsync() => CommandAsync(async token =>
    {
        if (Current is { Exited: false } session)
        {
            var grant = await connection!.TakeAsync(session.Id, session.Epoch, token);
            var view = await connection.ReadAsync(session.Id, -1, token);
            if (view.Session.Epoch >= grant.Epoch && state.Apply(view))
                SetMessage(CanWrite ? "Input control granted" : "Input control moved to another client");
        }
    });

    public Task DetachAsync() => CommandAsync(DetachCoreAsync);

    public Task DetachAsync(Guid id) => CommandAsync(async token =>
    {
        if (Current?.Id == id)
            await DetachCoreAsync(token);
        else
            await connection!.DetachAsync(id, token);
    });

    public Task CloseAsync(Guid id, long epoch) => CommandAsync(async token =>
    {
        if (Current is { CanWrite: true, Exited: false } session && session.Id == id && session.Epoch == epoch)
        {
            await connection!.CloseAsync(id, epoch, token);
            ResetAttachment();
            await ListAsync(token);
            SetMessage("Session ended");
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
        if (binding.Controller != this) return false;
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
        finally { operations.Release(); }
    }

    public Task WriteAsync(string text, Guid id, long epoch) =>
        ActiveWriter is { } target && target.Id == id && target.Epoch == epoch
            ? WriteAsync(text, target) : Task.CompletedTask;

    public async Task WriteAsync(string text, SessionTarget target)
    {
        if (ActiveWriter != target) return;
        if (pendingInputs >= 64)
        {
            SetMessage("Input queue full");
            return;
        }
        pendingInputs++;
        try
        {
            await RunAsync(async token =>
            {
                if (ActiveWriter == target)
                    await connection!.WriteAsync(target.Id, target.Epoch, text, token);
            });
        }
        finally
        {
            pendingInputs--;
        }
    }

    public Task ResizeAsync((int Columns, int Rows) grid) =>
        ActiveWriter is { } target ? ResizeAsync(grid, target) : Task.CompletedTask;

    public Task ResizeAsync((int Columns, int Rows) grid, SessionTarget target)
    {
        if (ActiveWriter != target || state.Size == grid)
            return Task.CompletedTask;
        return RunAsync(async token =>
        {
            if (ActiveWriter != target || state.Size == grid)
                return;
            await connection!.ResizeAsync(target.Id, target.Epoch, grid.Columns, grid.Rows, token);
            if (ActiveWriter == target) state.Size = grid;
        });
    }

    public async Task<TerminalResourceSnapshot> ReadResourcesAsync(Guid id, SessionTarget? writer,
        int? basisPoints, CancellationToken cancellation)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellation);
        await operations.WaitAsync(request.Token);
        try
        {
            if (Current?.Id != id || connection is not { } owner)
                throw new InvalidOperationException("The selected session is unavailable.");
            if (basisPoints is null) return await owner.ReadResourcesAsync(id, request.Token);
            if (writer is not { } target || ActiveWriter != target)
                throw new InvalidOperationException("Input control changed. Take control to adjust the CPU limit.");
            return await owner.SetCpuLimitAsync(id, target.Epoch, basisPoints.Value, request.Token);
        }
        finally { operations.Release(); }
    }

    internal async Task<SessionHostInventory?> ReadSessionHostInventoryAsync(CancellationToken cancellation)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellation);
        await operations.WaitAsync(request.Token);
        try
        {
            if (connection is not { } owner) return null;
            var sessions = await owner.ListAsync(request.Token);
            return connection == owner ? new(owner.Generation, owner.OwnerProcessId, sessions) : null;
        }
        finally { operations.Release(); }
    }

    internal async Task<TerminalResourceSnapshot> BudgetCpuAsync(Guid generation, Guid id, long epoch,
        int? basisPoints, Func<bool> stillCurrent, CancellationToken cancellation)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellation);
        await operations.WaitAsync(request.Token);
        try
        {
            if (connection is not { } owner || owner.Generation != generation || Busy || !stillCurrent())
                throw new InvalidOperationException("The terminal changed. Refresh and review the plan.");
            var session = (await owner.ListAsync(request.Token)).SingleOrDefault(item => item.Id == id);
            if (connection != owner || session is not { CanWrite: true, Exited: false } ||
                session.Epoch != epoch || Busy || !stillCurrent())
                throw new InvalidOperationException("Writer changed. Refresh and review the plan.");
            if (basisPoints is null) return await owner.ReadResourcesAsync(id, request.Token);
            if (basisPoints is < 1 or > TerminalResourceSnapshot.CpuPolicyMaxBasisPoints)
                throw new ArgumentOutOfRangeException(nameof(basisPoints));
            return await owner.SetCpuLimitAsync(id, epoch, basisPoints.Value, request.Token);
        }
        finally { operations.Release(); }
    }

    private async Task RefreshListAsync()
    {
        if (connection is not null && operations.CurrentCount != 0)
            await RunAsync(ListAsync);
    }

    private async Task FollowAsync()
    {
        var token = lifetime.Token;
        while (!token.IsCancellationRequested && Current is { } attached && connection is { } active)
        {
            try
            {
                var view = await active.ReadAsync(attached.Id, state.Offset, token);
                if (!ReferenceEquals(attached, Current) || connection != active || token.IsCancellationRequested)
                    continue;
                bool outputOnly = view.Frame is { Gap: false } && state.Frame is not null &&
                    attached == view.Session && state.Offset >= 0;
                if (!state.Apply(view)) continue;
                if (outputOnly)
                {
                    OutputChanged?.Invoke();
                    continue;
                }
                if (attached.CanWrite != view.Session.CanWrite || attached.Epoch != view.Session.Epoch)
                    SetMessage(view.Session.CanWrite ? "Input control granted" : "Input control moved to another client");
                if (view.Frame is { Gap: true })
                    SetMessage("Some output was missed. Screen restored from the host.");
                if (attached != Current || view.Frame is not null)
                    Changed?.Invoke();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (InvalidOperationException exception) when (exception.Message is "session_closed" or "not_attached" or "session_missing")
            {
                if (ReferenceEquals(attached, Current))
                {
                    ResetAttachment();
                    SetMessage("This session is no longer attached.");
                }
            }
            catch (Exception exception)
            {
                await RunAsync(_ => active == connection ? LostAsync(exception) : Task.CompletedTask);
                return;
            }
        }
    }

    private async Task ListAsync(CancellationToken token)
    {
        var sessions = await connection!.ListAsync(token);
        if (!sessions.SequenceEqual(Sessions))
        {
            Sessions = sessions;
            Changed?.Invoke();
        }
    }

    private async Task DetachCoreAsync(CancellationToken token)
    {
        if (Current is not { } session)
            return;
        await connection!.DetachAsync(session.Id, token);
        ResetAttachment();
        SetMessage("Detached. Session stays open.");
    }

    private void Attach(SessionInfo session)
    {
        ResetAttachment();
        state.Reset(session);
        if (follow.IsCompleted) follow = FollowAsync();
        SetMessage(session.CanWrite ? "Input control granted" : "Watching session");
    }

    private void ResetAttachment()
    {
        activation++;
        state.Reset();
        Changed?.Invoke();
    }

    private async Task CommandAsync(Func<CancellationToken, Task> action)
    {
        if (Busy)
            return;
        Busy = true;
        Changed?.Invoke();
        try
        {
            await RunAsync(action);
        }
        finally
        {
            Busy = false;
            Changed?.Invoke();
        }
    }

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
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
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (InvalidOperationException exception)
        {
            SetMessage(exception.Message switch
            {
                "stale_epoch" or "observer" => "Input control changed. Take control to resume.",
                "session_closed" or "session_exited" or "session_missing" => "The session has ended.",
                "input_outcome_unknown" => "Input timed out. Check the screen before typing again.",
                "console_unavailable" => "The console package is missing or damaged. Check the installation.",
                "unsupported_shell" or "shell_unavailable" => "This shell is unavailable.",
                "invalid_working_directory" => "The approved working folder is unavailable.",
                "working_directory_unavailable" => "The session host cannot start terminals in an approved folder.",
                "shell_start_failed" => "The host could not start this shell.",
                "session_limit" => "The host has reached its session limit.",
                "domain_limit" => "The selected domain has reached its session limit.",
                "cli_unavailable" => "This host does not support CLI launch.",
                "extension_provider_unavailable" => "The host could not open this extension provider.",
                "extension_provider_denied" => "The package does not declare this session provider.",
                "extension_permission_denied" => "The host did not accept the provider's approved permissions.",
                "extension_changed" => "The extension package changed. Register it again before approval.",
                "cli_approval_changed" => "The executable identity or discovery source changed. Review it again.",
                "invalid_cli_launch" => "The executable, arguments, or directory are invalid.",
                "unknown_domain" => "The selected resource domain is unavailable.",
                "unknown_op" => "This host does not support the requested operation.",
                _ => exception.Message
            });
        }
        catch (Exception exception)
        {
            await LostAsync(exception);
        }
        finally
        {
            operations.Release();
        }
    }

    private async Task LostAsync(Exception exception)
    {
        timer.Stop();
        var lost = connection;
        connection = null;
        Sessions = [];
        Shells = [];
        ResetAttachment();
        SetMessage($"Connection ended · {exception.Message}");
        if (lost is not null)
            await lost.DisposeAsync();
    }

    public void SetMessage(string text)
    {
        Message = text;
        Changed?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        timer.Stop();
        await lifetime.CancelAsync();
        await follow;
        await operations.WaitAsync();
        if (connection is not null)
            await connection.DisposeAsync();
        operations.Release();
        operations.Dispose();
        lifetime.Dispose();
    }
}
