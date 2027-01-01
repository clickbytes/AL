using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Bench;

/// <summary>A terminal of AL's session host, read through its frames as the desktop reads it.</summary>
internal sealed class HostTerminal(SessionClient client, SessionInfo session) : IShellTerminal
{
    private long offset = -1;

    internal static async Task<HostTerminal> OpenAsync(SessionClient client, string folder, CancellationToken ct) =>
        new(client, await client.CreateInFolderAsync("cmd", Measurement.Columns, Measurement.Rows, folder, null, ct));

    public Task SendAsync(string input, CancellationToken ct) =>
        client.WriteAsync(session.Id, session.Epoch, input, ct);

    public async Task<string> WaitForAsync(string[] markers, CancellationToken ct)
    {
        while (true)
        {
            var view = await client.ReadAsync(session.Id, offset, ct);
            if (view.Session.Exited) throw new InvalidOperationException("The shell in AL ended.");
            if (view.Frame is not { } frame) continue;
            offset = frame.Offset;
            foreach (var text in Lines(frame))
                if (markers.FirstOrDefault(text.Contains) is { } found) return found;
        }
    }

    public async Task<string> RecentAsync(CancellationToken ct) =>
        (await client.ReadAsync(session.Id, -1, ct)).Frame is { } frame ? string.Join('\n', Lines(frame)) : "";

    private static IEnumerable<string> Lines(TerminalFrame frame) => frame.Runs.GroupBy(run => run.Row)
        .OrderBy(row => row.Key).Select(row => string.Concat(row.OrderBy(run => run.Column).Select(run => run.Text)));

    public async ValueTask DisposeAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await client.CloseAsync(session.Id, session.Epoch, limit.Token);
    }
}
