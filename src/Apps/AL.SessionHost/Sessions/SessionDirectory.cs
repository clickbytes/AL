using System.Collections.Concurrent;
using AL.Agents;
using AL.Resources;
using AL.Session.Transport;
using AL.Session.Contracts;

namespace AL.SessionHost;

internal sealed partial class SessionDirectory(ITerminalProvider provider, IExtensionTerminalProvider? extensionProvider = null,
    Func<Guid>? nextSessionId = null, Func<string?>? sshExecutable = null, Func<AgentProfileStore>? agentProfiles = null,
    AgentRunRecorder? runs = null, TimeProvider? clock = null)
{
    private readonly ConcurrentDictionary<Guid, (OwnedSession Session, ReservationToken Reservation, string Domain)> sessions = new();
    // Those that have left the sessions and have not ended yet.
    private readonly ConcurrentDictionary<Guid, Task> removals = new();
    private readonly object removalGate = new();
    private readonly EndedSessions ended = new();
    private readonly ExtensionWorkers extensions = new();
    private readonly ResourceAdmission admission = SessionDomainPolicy.CreateAdmission();
    internal SessionEventBuffer Events { get; } = new();
    // A terminal that has left the sessions still has its console to end. Read in the order in which it moves.
    internal bool Empty => sessions.IsEmpty && removals.IsEmpty;

    internal Task DisconnectAsync(Guid client) =>
        Task.WhenAll(sessions.Values.Select(entry => entry.Session.DisconnectAsync(client)).Append(extensions.DisconnectAsync(client)));

    /// <param name="all">Ends every session and also waits for those that are being closed already.</param>
    internal async Task ReapAsync(bool all = false)
    {
        try
        {
            await Task.WhenAll(sessions.Values.Select(entry => entry.Session).Where(s => all || s.Exited)
                .Select(s => TryRemoveAsync(s, all ? SessionEndReason.Shutdown : SessionEndReason.Exited)));
        }
        finally
        {
            if (all) await Task.WhenAll(removals.Values);
        }
    }

    private async Task TryRemoveAsync(OwnedSession session, SessionEndReason reason)
    {
        (OwnedSession Session, ReservationToken Reservation, string Domain) entry;
        TaskCompletionSource removal;
        lock (removalGate)
        {
            if (!sessions.TryGetValue(session.Id, out entry) || !ReferenceEquals(entry.Session, session)) return;
            // Register before removing the session. A concurrent shutdown finds it in one of the two.
            removal = new(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!removals.TryAdd(session.Id, removal.Task)) return;
            sessions.TryRemove(session.Id, out _);
        }
        var failed = true;
        SessionEnd? summary = null;
        try
        {
            summary = await session.SummarizeAsync(reason);
            await session.EndAsync();
            summary = session.WithLastFrame(summary);
            failed = false;
        }
        catch (Exception failure) { HostFailures.Report("sessions.reap", failure); }
        finally
        {
            try
            {
                // A close has released the place already when its programs stopped. A second release changes nothing.
                admission.Release(entry.Reservation);
                var how = session.DrainFailed ? SessionEndReason.DrainFailure : summary?.Reason ?? reason;
                session.RecordEnd(how, failed);
                runs?.Ended(session.Id, how);
                // Kept before the removal completes, so a question that waited for it finds the answer.
                if (summary is not null) ended.Remember(summary);
            }
            catch (Exception failure) { HostFailures.Report("sessions.reap", failure); }
            finally
            {
                removals.TryRemove(session.Id, out _);
                removal.SetResult();
            }
        }
    }

    /// <summary>Null while the terminal runs, and for one that ended too long ago.</summary>
    internal async Task<SessionEnd?> ReadEndAsync(Guid id)
    {
        if (sessions.TryGetValue(id, out var entry))
        {
            if (!entry.Session.Closed && !entry.Session.Exited) return null;
            // A window can see the exit before the reaper comes round.
            await TryRemoveAsync(entry.Session, SessionEndReason.Exited);
        }
        if (removals.TryGetValue(id, out var removal)) await removal;
        return ended.Find(id);
    }

    private ITerminalProvider Provider => provider;
    private AgentLaunchPolicy Agents { get; } = new(agentProfiles ?? AgentProfileStore.OpenDefault, AgentCatalog.BuiltIn);
    internal string? SshExecutable => sshExecutable?.Invoke() ?? SshLaunchPolicy.FindExecutable();
    private Guid NextSessionId() => nextSessionId?.Invoke() ?? Guid.NewGuid();

    private OwnedSession CreateOwnedSession(ITerminalSession terminal, string label, Guid client, Guid? profileId) =>
        new(terminal, label, client, extensions.RetireSessionAsync, NextSessionId(), Events, clock)
        { ProfileId = profileId };

    private bool TryPublish(OwnedSession session, ReservationToken reservation, string domain, AgentRunStart? run) =>
        Events.Publish(session, () =>
        {
            if (sessions.ContainsKey(session.Id) || removals.ContainsKey(session.Id)) return false;
            // Before the session can be seen, because its end must follow its start.
            if (run is not null) runs?.Started(session, run);
            return sessions.TryAdd(session.Id, (session, reservation, domain));
        });

    internal IEnumerable<OwnedSession> ActiveSessions => sessions.Values.Select(item => item.Session);

    // Every request gets a reply. A cancelled one ends with its connection.
    internal async Task<Reply> HandleAsync(Request r, Reply reply, bool data, CancellationToken ct)
    {
        try { return await DispatchAsync(r, reply, data, ct); }
        catch (Exception failure) when (!ct.IsCancellationRequested)
        {
            HostFailures.Report(r.Op, failure);
            return reply with { Error = SessionErrorCodes.HostFailure };
        }
    }

    private async Task<Reply> DispatchAsync(Request r, Reply reply, bool data, CancellationToken ct)
    {
        var error = CommandPolicy.Check(r, data);
        if (error is not null) return reply with { Error = error };
        // Keep the stop route available through its usual ownership checks.
        if (r.Op.StartsWith("extensions.", StringComparison.Ordinal) && r.Op != "extensions.stop"
            && !PreviewFeatures.ExtensionsEnabled)
            return reply with { Error = SessionErrorCodes.ExtensionsDisabled };
        var extension = r.Op.StartsWith("extensions.", StringComparison.Ordinal);
        if (extension && r.Session == Guid.Empty) return await extensions.HandleAsync(r, reply, ct);
        if (r.Op == "shells") return reply with { Shells = provider.Available() };
        // The terminal that this one asks about has left the sessions.
        if (r.Session == Guid.Empty || r.Op == "terminal.end")
            return await SessionControlRoute.DispatchDirectory(r, reply, this, ct);
        if (!sessions.TryGetValue(r.Session, out var entry)) return reply with { Error = SessionErrorCodes.SessionMissing };
        var session = entry.Session;
        var close = r.Op is "close" or "close.idle";
        Reply result;
        try
        {
            if (extension)
                result = await session.WithWriterAsync(r, reply, ct, () => extensions.HandleAsync(r, reply, ct));
            else if (!data && SessionControlRoute.Dispatch(r, reply, session, ct, this, entry.Domain) is { } control)
                result = await control;
            else
                result = await session.ExecuteAsync(r, reply, ct);
        }
        catch (Exception) when (session.DrainFailed)
        {
            if (!close || !session.Closed) await TryRemoveAsync(session, SessionEndReason.DrainFailure);
            return reply with { Error = SessionErrorCodes.SessionClosed };
        }
        finally
        {
            // The directory entry leaves synchronously. Shutdown waits for cleanup.
            if (close && session.Closed)
            {
                // Nothing of the terminal runs any more, so a new one can take its place while the console still closes.
                // Released here, because the reaper may have taken the entry while the programs were still stopping.
                if (session.ProgramsStopped) admission.Release(entry.Reservation);
                _ = TryRemoveAsync(session, session.DrainFailed ? SessionEndReason.DrainFailure : SessionEndReason.Closed);
            }
        }
        return result;
    }
}
