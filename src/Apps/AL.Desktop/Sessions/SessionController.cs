using AL.Discovery;
using AL.Extensions;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>
/// One connection to the session host and the terminal that it shows. It builds the parts that do the work, forwards
/// to them and raises their events.
/// </summary>
internal sealed class SessionController : IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly SessionConnection host;
    private readonly AttachmentState state = new();
    private readonly SessionCommands commands;
    private readonly SessionOutputFollower output;
    private readonly SessionAttachment attachment;
    private readonly SessionInventory inventory;
    private readonly SessionLauncher launcher;
    private readonly SessionReader reader;
    private readonly SessionClosing closing;
    private readonly SessionReconnection reconnection;
    private readonly SessionResourceAccess resources;
    private Task? disposal;

    public SessionController() : this(new SessionConnection(Connection.OpenAsync)) { }

    internal SessionController(SessionConnection host)
    {
        this.host = host;
        commands = new(lifetime.Token, OnChanged, Report, LostAsync);
        output = new(host, state, OnChanged, () => OutputChanged?.Invoke(), SetMessage, Report, ResetAttachment,
            (active, error) => commands.RunAsync(_ => active == host.Current ? LostAsync(error) : Task.CompletedTask),
            OnTerminalEndedAsync);
        attachment = new(host, state, commands, output, lifetime.Token, OnChanged, SetMessage, Report);
        inventory = new(host, state, commands, OnChanged, SetMessage);
        launcher = new(host, state, commands, attachment, inventory, lifetime.Token, Report);
        reader = new(host, state, () => attachment.Activation, commands, lifetime.Token, Report);
        closing = new(host, state, attachment, inventory, commands, SetMessage, end => TerminalEnded?.Invoke(end));
        reconnection = new(host, state, attachment, inventory, lifetime.Token, OnChanged, SetMessage, Report, Tell,
            (revision, epoch) => RestoredControl.WatchRelease(this, revision, epoch));
        resources = new(() => host.Current, () => ActiveWriter, () => Current?.Id, () => Busy, commands.Gate,
            lifetime.Token, LostAsync);
    }

    public event Action? Changed;
    // Subsequent output for the same ready attachment only invalidates the terminal surface.
    internal event Action? OutputChanged;
    /// <summary>Something that the window says, not only the pane of this terminal.</summary>
    internal event SessionReport? Reported;
    internal event Action<EndedTerminal>? TerminalEnded;

    public SessionInfo? Current => state.Current;
    public TerminalFrame? Frame => state.Frame;
    internal TerminalSignals Signals => state.Signals;
    public bool CanWrite => attachment.CanWrite;
    /// <summary>Off for a pane: the link of its window already asks for the list.</summary>
    internal bool ListsByItself { init => inventory.Polls = value; }
    // The view checks set the two lists in place of a host.
    public IReadOnlyList<SessionInfo> Sessions
    {
        get => inventory.Sessions;
        internal set => inventory.Sessions = value;
    }
    /// <summary>The shells of the host by their plain names.</summary>
    public IReadOnlyList<string> Shells
    {
        get => inventory.Shells;
        internal set => inventory.Shells = value;
    }
    public bool Connected => !lifetime.IsCancellationRequested && host.Current is not null;
    internal long Activation => attachment.Activation;
    internal Guid Generation => host.Generation;
    internal int OwnerProcessId => host.Current?.OwnerProcessId ?? 0;
    public bool Busy => commands.Busy;
    /// <summary>Whether no exchange with the host is under way.</summary>
    internal bool Idle => commands.Idle;
    internal enum InputOperation { None, Connecting, Attaching, CheckingControl, TakingControl }
    internal InputOperation PendingInputOperation => commands.PendingInputOperation;
    internal bool Reconnecting => reconnection.Reconnecting;
    internal int PendingInputs => attachment.PendingInputs;
    public string Message { get; private set; } = "Connecting to session host…";
    /// <summary>The last failure that was reported while there was no connection.</summary>
    internal string? ConnectionFailure { get; private set; }

    public Task StartAsync() => commands.CommandAsync(inventory.ConnectAsync, InputOperation.Connecting);

    public Task<SessionInfo?> CreateAsync(string shell, (int Columns, int Rows) grid, bool keepTabs = false) =>
        launcher.CreateAsync(shell, grid, keepTabs);

    public Task<SessionInfo?> CreateSshAsync(SshDestination destination, (int Columns, int Rows) grid,
        string? domain = null, bool keepTabs = false) => launcher.CreateSshAsync(destination, grid, domain, keepTabs);

    public Task<SessionInfo?> CreateInDomainAsync(string shell, (int Columns, int Rows) grid, string domain) =>
        launcher.CreateInDomainAsync(shell, grid, domain);

    public Task<SessionInfo?> CreateInFolderAsync(string shell, (int Columns, int Rows) grid, string folder,
        string? domain) => launcher.CreateInFolderAsync(shell, grid, folder, domain);

    public Task<SessionInfo?> CreateCliAsync(CliApproval approval, string[] arguments, string workingDirectory,
        (int Columns, int Rows) grid, string? domain = null) =>
        launcher.CreateCliAsync(approval, arguments, workingDirectory, grid, domain);

    internal Task<SessionInfo?> CreateAgentAsync(Guid profileId, CliApproval approval, AgentStartMode start,
        string? conversationId, string workingDirectory, (int Columns, int Rows) grid, string? domain = null) =>
        launcher.CreateAgentAsync(profileId, approval, start, conversationId, workingDirectory, grid, domain);

    internal Task<SessionInfo?> CreateAgentShellAsync(Guid profileId, string shell, string? workingDirectory,
        (int Columns, int Rows) grid, string? domain = null) =>
        launcher.CreateAgentShellAsync(profileId, shell, workingDirectory, grid, domain);

    internal Task<SessionInfo?> CreateExtensionSessionAsync(ExtensionPackage package, string provider,
        IReadOnlySet<string> permissions, (int Columns, int Rows) grid, string? domain) =>
        launcher.CreateExtensionSessionAsync(package, provider, permissions, grid, domain);

    public Task AttachAsync(Guid id, bool keepTabs = false, Guid? expectedGeneration = null) =>
        attachment.AttachAsync(id, keepTabs, expectedGeneration);

    public Task TakeAsync() => attachment.RequestControlAsync(false);
    internal Task ClaimIfFreeAsync() => Current is { Exited: false, CanWrite: false }
        ? attachment.RequestControlAsync(true) : Task.CompletedTask;

    public Task DetachAsync() => attachment.DetachAsync();

    public Task DetachAsync(Guid id) => attachment.DetachAsync(id);

    public SessionTarget? ActiveWriter => attachment.ActiveWriter;

    public Task WriteAsync(string text, Guid id, long epoch) => attachment.WriteAsync(text, id, epoch);

    public Task<bool> WriteAsync(string text, SessionTarget target) => attachment.WriteAsync(text, target);

    public Task ResizeAsync((int Columns, int Rows) grid) => attachment.ResizeAsync(grid);

    public Task ResizeAsync((int Columns, int Rows) grid, SessionTarget target, Func<bool>? stillCurrent = null) =>
        attachment.ResizeAsync(grid, target, stillCurrent);

    public Task CloseAsync(Guid id, long epoch) => closing.CloseAsync(id, epoch);

    internal Task<EndResult> EndAsync(Guid id, bool onlyIfIdle, Func<SessionInfo, bool>? stillSame = null) =>
        closing.EndAsync(id, onlyIfIdle, stillSame);

    internal TimeSpan IdleAnswerLimit { get => reader.IdleAnswerLimit; set => reader.IdleAnswerLimit = value; }

    internal Task<bool?> ReadIdleAsync(Guid id) => reader.ReadIdleAsync(id);

    internal Task<SessionEnd?> ReadEndAsync(Guid id) => reader.ReadEndAsync(id);

    internal Task<TerminalHistoryPage?> ReadHistoryAsync(long offset, int before) =>
        reader.ReadHistoryAsync(offset, before);

    /// <summary>Null when this terminal can no longer be asked.</summary>
    internal Task<TerminalPrompts?> ReadPromptsAsync() => reader.ReadPromptsAsync();

    /// <summary>Receives the accounts of live sessions with each session list. Set it for one controller per window.</summary>
    internal Action<IReadOnlyList<SessionProfile>>? ProfilesReported
    {
        get => inventory.ProfilesReported;
        set => inventory.ProfilesReported = value;
    }

    /// <summary>
    /// Receives the program states with each session list, or null once they are unknown.
    /// Set it for one controller per window.
    /// </summary>
    internal Action<IReadOnlyList<SessionProgram>?>? ProgramsReported
    {
        get => inventory.ProgramsReported;
        set => inventory.ProgramsReported = value;
    }

    /// <summary>Like <see cref="ReadSessionProfilesAsync"/>, but null when the host could not be asked.</summary>
    internal Task<IReadOnlyList<SessionProfile>?> TryReadSessionProfilesAsync() => inventory.TryReadProfilesAsync();

    /// <summary>The profile of each live agent terminal. Empty without a connection.</summary>
    internal Task<IReadOnlyList<SessionProfile>> ReadSessionProfilesAsync() => inventory.ReadProfilesAsync();

    internal Task RefreshListAsync() => inventory.ListInTurnAsync();

    internal SessionExtensionBinding? CaptureExtensionTarget() =>
        ActiveWriter is { } target && host.Current is { } owner && Current is { } session
            ? new(this, owner, target, session.Shell, session.ProcessId)
            : null;

    internal bool HasExtensionTarget(SessionExtensionBinding binding, bool foreground)
    {
        if (binding.Controller != this || lifetime.IsCancellationRequested) return false;
        if (foreground) return binding.IsForeground(host.Current, ActiveWriter);
        // A tab switch can retain the original membership. Cleanup uses only that lease.
        return binding.CanStop(host.Current, Current);
    }

    internal async Task<ExtensionControlResult> RunExtensionAsync(SessionExtensionBinding binding, bool foreground,
        Func<CancellationToken, Task<ExtensionControlResult>> action, CancellationToken ct)
    {
        void Require()
        {
            if (!HasExtensionTarget(binding, foreground)) throw new ExtensionTargetUnavailableException();
        }

        Require();
        // The target is checked again once it is this call's turn.
        return await commands.ExchangeAsync(token =>
        {
            Require();
            return action(token);
        }, () => host.Current?.IsControlLaneClosed == true, ct);
    }

    public Task<TerminalDomainsSnapshot> ReadDomainsAsync(CancellationToken ct) => resources.ReadDomainsAsync(ct);

    public Task<TerminalDomainsSnapshot> SetDomainLimitAsync(SessionTarget target, string domain, int slots,
        CancellationToken ct) => resources.SetDomainLimitAsync(target, domain, slots, ct);

    internal Task<TerminalResourceSnapshot> ReadResourcesAsync(Guid id, SessionTarget? writer,
        CpuWrite? write, CancellationToken cancellation) => DevReadingOutage.IsActive
            ? Task.FromException<TerminalResourceSnapshot>(new InvalidOperationException("Resource reading unavailable (injected)."))
            : resources.ReadResourcesAsync(id, writer, write, cancellation);

    /// <summary>Reads a terminal that this connection does not hold.</summary>
    internal Task<TerminalResourceSnapshot> SampleResourcesAsync(Guid id, CancellationToken cancellation) =>
        DevReadingOutage.IsActive
            ? Task.FromException<TerminalResourceSnapshot>(new InvalidOperationException("Resource reading unavailable (injected)."))
            : resources.SampleAsync(id, cancellation);

    // Developer-mode fault injection (Dev/Chaos). Both hooks are inert until a dev command uses them.
    internal ChaosFault DevReadingOutage { get; } = new();

    // Runs the real connection-loss path, including a fresh attachment on the same host.
    internal Task DevSimulateLossAsync() =>
        commands.RunAsync(_ => LostAsync(new IOException("Connection lost (injected by developer mode).")));

    internal Task<SessionHostInventory?> ReadSessionHostInventoryAsync(CancellationToken cancellation) =>
        resources.ReadSessionHostInventoryAsync(cancellation);

    internal Task<TerminalResourceSnapshot> BudgetCpuAsync(Guid generation, Guid id, long epoch,
        CpuWrite? write, Func<bool> stillCurrent, CancellationToken cancellation, CpuBudgetChange? change = null) =>
        resources.BudgetCpuAsync(generation, id, epoch, write, stillCurrent, cancellation, change);

    internal Task<TerminalResourceSnapshot> ApplyLimitsAsync(SessionTarget writer, TerminalJobLimits limits,
        CancellationToken cancellation) => resources.ApplyLimitsAsync(writer, limits, cancellation);

    /// <summary>Says why a launch on this controller was not tried.</summary>
    internal void Refuse(string reason) => Report(reason, NoticeSeverity.Warning);

    private void OnChanged() => Changed?.Invoke();

    private void ResetAttachment() => attachment.Reset();

    private Task LostAsync(Exception failure) => reconnection.LostAsync(failure);

    private Task OnTerminalEndedAsync(Guid id) => closing.OnEndedAsync(id);

    private void SetMessage(string text)
    {
        Message = text;
        Changed?.Invoke();
    }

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
        inventory.ProgramsReported?.Invoke(null);
        return new(disposal ??= CloseConnectionAsync());
    }

    private async Task CloseConnectionAsync()
    {
        inventory.Dispose();
        await lifetime.CancelAsync();
        try { await output.Completion; }
        finally
        {
            try
            {
                await commands.CloseAsync(async () =>
                {
                    state.Reset();
                    if (host.Disconnect() is { } owner) await owner.DisposeAsync();
                });
            }
            finally { lifetime.Dispose(); }
        }
    }
}
