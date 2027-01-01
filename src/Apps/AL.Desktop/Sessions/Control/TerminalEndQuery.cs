using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

// A program can end at any moment. Its pane says so, therefore a call that came too late is no failure.
internal static class TerminalEndQuery
{
    /// <summary>Null while the terminal runs, and when the host does not know how it ended or refuses.</summary>
    internal static async Task<SessionEnd?> ReadAsync(Connection owner, Guid id, CancellationToken token)
    {
        try { return await owner.ReadEndAsync(id, token); }
        catch (Exception refusal) when (refusal is SessionProtocolException or InvalidDataException or InvalidOperationException)
        {
            UiFailureReporter.Record(refusal, "End of a terminal");
            return null;
        }
    }

    /// <summary>Makes a call about one terminal. A refusal because the terminal has ended is left to its reader.</summary>
    internal static async Task UnlessEndedAsync(Connection owner, Guid id, Func<Task> call, CancellationToken token)
    {
        try { await call(); }
        catch (InvalidOperationException)
        {
            if (await ReadAsync(owner, id, token) is null) throw;
        }
    }
}
