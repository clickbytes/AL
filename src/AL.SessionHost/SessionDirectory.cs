using System.Collections.Concurrent;
using System.ComponentModel;
using AL.Session.Transport;
using AL.Session.Contracts;

namespace AL.SessionHost;

internal sealed class SessionDirectory(ITerminalProvider provider)
{
    private readonly ConcurrentDictionary<Guid, OwnedSession> sessions = new();
    private readonly SemaphoreSlim capacity = new(8, 8);
    internal bool Empty => sessions.IsEmpty;

    internal Task DisconnectAsync(Guid client) =>
        Task.WhenAll(sessions.Values.Select(s => s.DisconnectAsync(client)));

    internal Task ReapAsync(bool all = false) =>
        Task.WhenAll(sessions.Values.Where(s => all || s.Exited).Select(RemoveAsync));

    private async Task RemoveAsync(OwnedSession session)
    {
        if (!sessions.TryRemove(session.Id, out _)) return;
        try { await session.EndAsync(); }
        finally { capacity.Release(); }
    }

    private async Task<Reply> CreateAsync(Request r, Reply reply, CancellationToken ct)
    {
        if (!capacity.Wait(0)) return reply with { Error = "session_limit" };
        bool published = false;
        ITerminalSession? terminal = null;
        try
        {
            if (!provider.Supports(r.Text!)) return reply with { Error = "unsupported_shell" };
            terminal = await provider.StartAsync(r.Text!, r.Columns, r.Rows, ct);
            var session = new OwnedSession(terminal, r.Text!, r.Client);
            published = sessions.TryAdd(session.Id, session);
            if (!published) return reply with { Error = "session_conflict" };
            return reply with { Info = session.Describe(r.Client) };
        }
        catch (InvalidDataException) { return reply with { Error = "console_unavailable" }; }
        catch (FileNotFoundException) { return reply with { Error = "shell_unavailable" }; }
        catch (Win32Exception) { return reply with { Error = "shell_start_failed" }; }
        finally
        {
            if (!published)
            {
                capacity.Release();
                if (terminal is not null) await terminal.DisposeAsync();
            }
        }
    }

    internal async Task<Reply> HandleAsync(Request r, Reply reply, bool data, CancellationToken ct)
    {
        var error = CommandPolicy.Check(r, data);
        if (error is not null) return reply with { Error = error };
        if (r.Op == "shells") return reply with { Shells = provider.Available() };
        if (r.Op == "list")
            return reply with { Sessions = sessions.Values.Select(s => s.Describe(r.Client))
                .Where(s => !s.Exited).OrderBy(s => s.StartedUtcTicks).ToArray() };
        if (r.Op == "create") return await CreateAsync(r, reply, ct);
        if (!sessions.TryGetValue(r.Session, out var session)) return reply with { Error = "session_missing" };
        Reply result;
        try { result = await session.ExecuteAsync(r, reply, ct); }
        catch (Exception) when (session.DrainFailed)
        {
            await RemoveAsync(session);
            return reply with { Error = "session_closed" };
        }
        if (r.Op == "close" && result.Error is null) await RemoveAsync(session);
        return result;
    }
}
