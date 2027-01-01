using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>What the host offers and runs, as it last said, and the listing that keeps that up to date.</summary>
internal sealed class SessionInventory : IDisposable
{
    // A few failed reads keep the last states. After that they are too old to show.
    private const int ToleratedProgramFailures = 2;
    private readonly SessionConnection host;
    private readonly AttachmentState state;
    private readonly SessionCommands commands;
    private readonly Action changed;
    private readonly Action<string> setMessage;
    private readonly SessionListPolling polling;
    private bool profileReadFailed;
    private int programFailures;

    internal SessionInventory(SessionConnection host, AttachmentState state, SessionCommands commands, Action changed,
        Action<string> setMessage)
    {
        this.host = host;
        this.state = state;
        this.commands = commands;
        this.changed = changed;
        this.setMessage = setMessage;
        polling = new SessionListPolling(RefreshAsync);
    }

    /// <summary>Whether the list is asked for again and again, not only at the connection.</summary>
    internal bool Polls { get; set; } = true;
    internal IReadOnlyList<SessionInfo> Sessions { get; set; } = [];
    /// <summary>The shells of the host by their plain names.</summary>
    internal IReadOnlyList<string> Shells { get; set; } = [];
    /// <summary>The shells as the host names them, which a launch asks for.</summary>
    internal IReadOnlyList<string> HostShells { get; private set; } = [];
    internal Action<IReadOnlyList<SessionProfile>>? ProfilesReported { get; set; }
    internal Action<IReadOnlyList<SessionProgram>?>? ProgramsReported { get; set; }

    /// <summary>Connects once and reads what the host has. The caller holds the operation gate.</summary>
    internal async Task ConnectAsync(CancellationToken token)
    {
        if (host.Current is not null) return;
        (HostShells, Sessions) = await host.OpenAsync(token);
        Shells = ShellSelection.Listed(HostShells);
        setMessage(Shells.Count == 0 ? "No supported shell found" : "Ready");
        if (Polls) polling.Start();
    }

    /// <summary>Lists again, unless another exchange is under way.</summary>
    internal async Task RefreshAsync()
    {
        if (host.Current is not null && commands.Idle)
            await commands.RunAsync(ListAsync);
    }

    /// <summary>
    /// For a caller that has just changed something. A list that is under way may have been answered before that, so
    /// this one waits for its turn.
    /// </summary>
    internal Task ListInTurnAsync() => host.Current is null ? Task.CompletedTask : commands.RunAsync(async token =>
    {
        if (host.Current is not null) await ListAsync(token);
    });

    /// <summary>The caller holds the operation gate.</summary>
    internal async Task ListAsync(CancellationToken token)
    {
        var owner = host.Owner;
        var sessions = await owner.ListAsync(token);
        // A reply of a connection that is gone says nothing about the current one. This holds for each list here.
        if (host.Current != owner) return;
        // The host may forget the attached terminal before its reader has handled that, and why, it ended.
        if (state.Current is { } attached && sessions.All(session => session.Id != attached.Id))
            sessions = [.. sessions, attached];
        if (!sessions.SequenceEqual(Sessions))
        {
            Sessions = sessions;
            changed();
        }
        await ReportProfilesAsync(owner, token);
        await ReportProgramsAsync(owner, token);
    }

    /// <summary>Takes an ended terminal from the list before the host is asked again.</summary>
    internal void Forget(Guid id) => Sessions = Sessions.Where(other => other.Id != id).ToArray();

    internal void StopPolling() => polling.Stop();

    /// <summary>Nothing that a lost host said holds any more.</summary>
    internal void Clear()
    {
        ProgramsReported?.Invoke(null);
        Sessions = [];
        Shells = [];
        HostShells = [];
    }

    /// <summary>Like <see cref="ReadProfilesAsync"/>, but null when the host could not be asked.</summary>
    internal async Task<IReadOnlyList<SessionProfile>?> TryReadProfilesAsync()
    {
        IReadOnlyList<SessionProfile>? profiles = null;
        await commands.RunAsync(async token =>
        {
            if (host.Current is not { } owner) return;
            var read = await owner.ListSessionProfilesAsync(token);
            if (host.Current == owner) profiles = read;
        });
        return profiles;
    }

    /// <summary>The profile of each live agent terminal. Empty without a connection.</summary>
    internal async Task<IReadOnlyList<SessionProfile>> ReadProfilesAsync() => await TryReadProfilesAsync() ?? [];

    private async Task ReportProgramsAsync(Connection owner, CancellationToken token)
    {
        if (ProgramsReported is not { } report) return;
        try
        {
            var programs = await owner.ListSessionProgramsAsync(token);
            token.ThrowIfCancellationRequested();
            if (host.Current != owner) return;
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
            var profiles = await owner.ListSessionProfilesAsync(token);
            if (host.Current != owner) return;
            report(profiles);
            profileReadFailed = false;
        }
        catch (Exception failure) when (!token.IsCancellationRequested)
        {
            if (!profileReadFailed) UiFailureReporter.Record(failure, "Agent accounts of sessions");
            profileReadFailed = true;
        }
    }

    public void Dispose() => polling.Dispose();
}
