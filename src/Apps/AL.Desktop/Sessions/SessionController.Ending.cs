using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

// A program can end at any moment. Its pane says so, therefore a call that came too late is no failure.
internal sealed partial class SessionController
{
    internal event Action<EndedTerminal>? TerminalEnded;

    /// <summary>Null while the terminal runs, and when the host does not know how it ended or cannot be asked.</summary>
    internal async Task<SessionEnd?> ReadEndAsync(Guid id)
    {
        SessionEnd? end = null;
        await RunAsync(async token =>
        {
            if (connection is { } owner) end = await QueryEndAsync(owner, id, token);
        });
        return end;
    }

    private static async Task<SessionEnd?> QueryEndAsync(Connection owner, Guid id, CancellationToken token)
    {
        try { return await owner.ReadEndAsync(id, token); }
        catch (Exception refusal) when (refusal is SessionProtocolException or InvalidDataException or InvalidOperationException)
        {
            UiFailureReporter.Record(refusal, "End of a terminal");
            return null;
        }
    }

    /// <summary>Makes a call about one terminal. A refusal because the terminal has ended is left to its reader.</summary>
    private static async Task UnlessEndedAsync(Connection owner, Guid id, Func<Task> call, CancellationToken token)
    {
        try { await call(); }
        catch (InvalidOperationException)
        {
            if (await QueryEndAsync(owner, id, token) is null) throw;
        }
    }

    // Waits for its turn, so that a launch or a close that is under way finishes first.
    private Task OnTerminalEndedAsync(Guid id) => RunAsync(async token =>
    {
        if (Current is not { } session || session.Id != id) return;
        var generation = Generation;
        var seen = state.Frame;
        var end = await QueryEndAsync(Owner, id, token);
        if (Current?.Id != id) return;
        // Told while the terminal is still the current one: whoever shows it keeps the pane before the list follows.
        try { TerminalEnded?.Invoke(new(session, generation, end, seen)); }
        finally
        {
            Sessions = Sessions.Where(other => other.Id != id).ToArray();
            ResetAttachment();
        }
    });
}
