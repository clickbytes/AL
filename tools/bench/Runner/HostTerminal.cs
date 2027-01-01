using AL.Session.Client;
using AL.Session.Contracts;
using System.Text;

namespace AL.Bench;

/// <summary>A terminal of AL's session host, read through its frames as the desktop reads it.</summary>
internal sealed class HostTerminal(SessionClient client, SessionInfo session) : IShellTerminal
{
    private long offset = -1;
    internal int ShellProcessId => session.ProcessId;
    internal int Reads { get; private set; }
    internal int Frames { get; private set; }
    internal long ScreenTextBytes { get; private set; }
    internal bool Counting { get; set; }

    internal static async Task<HostTerminal> OpenAsync(SessionClient client, string folder, CancellationToken ct) =>
        new(client, await client.CreateInFolderAsync("cmd", Measurement.Columns, Measurement.Rows, folder, null, ct));

    public Task SendAsync(string input, CancellationToken ct) =>
        client.WriteAsync(session.Id, session.Epoch, input, ct);

    public async Task<string> WaitForAsync(string[] markers, CancellationToken ct)
    {
        while (true)
        {
            if (await ReadAsync(ct) is not { } frame) continue;
            foreach (var text in Lines(frame))
                if (markers.FirstOrDefault(text.Contains) is { } found) return found;
        }
    }

    internal async Task<TerminalFrame?> ReadAsync(CancellationToken ct)
    {
        var view = await client.ReadAsync(session.Id, offset, ct);
        if (view.Session.Exited) throw new InvalidOperationException("The shell in AL ended.");
        if (Counting) Reads++;
        if (view.Frame is not { } frame) return null;
        offset = frame.Offset;
        if (Counting)
        {
            Frames++;
            foreach (var run in frame.Runs) ScreenTextBytes += Encoding.UTF8.GetByteCount(run.Text);
        }
        return frame;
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
