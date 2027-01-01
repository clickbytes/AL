using AL.Desktop;
using AL.Session.Contracts;

internal static class SshLossChecks
{
    internal static async Task RunAsync()
    {
        await EndSeenByTheReaderAsync();
        await CallsAboutAnEndedTerminalAsync();
    }

    private static async Task EndSeenByTheReaderAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = limit.Token;
        var session = new SessionInfo(Guid.NewGuid(), "ssh", 123, 456, 1, false, false);
        var frame = new TerminalFrame(7, 80, 24, 0, 0, true, false, false, [], []);
        var answer = new SessionEnd(session.Id, "ssh", SessionEndReason.Exited, 255, 60_000, frame);
        using var peer = new SessionReconnectChecks.Peer(Guid.NewGuid());
        await using var controller = new SessionController(new SessionConnection(token => peer.OpenAsync(null, token)));
        var ended = new TaskCompletionSource<EndedTerminal>(TaskCreationOptions.RunContinuationsAsynchronously);
        controller.TerminalEnded += end => ended.TrySetResult(end);

        var connecting = controller.StartAsync();
        await peer.InventoryAsync(session, ct);
        await connecting.WaitAsync(ct);
        var attaching = controller.AttachAsync(session.Id);
        await peer.ReplyAsync(await peer.ReceiveAsync("attach", ct), ct, session: session);
        await attaching.WaitAsync(ct);

        // The list can overtake the reader that finds the end.
        var listing = controller.RefreshListAsync();
        await peer.ReplyAsync(await peer.ReceiveAsync("list", ct), ct, sessions: []);
        await listing.WaitAsync(ct);
        Check(controller.Sessions.Any(item => item.Id == session.Id),
            "A list removed a terminal before its reader handled the end.");

        await peer.ViewAsync(session with { Exited = true }, frame, ct);
        await peer.ReplyAsync(await peer.ReceiveAsync("terminal.end", ct), ct, end: new(answer));
        var seen = await ended.Task.WaitAsync(ct);
        Check(seen.Session.Id == session.Id && seen.End is { ExitCode: 255 } && seen.Last?.Offset == 7,
            "The end of a terminal did not carry its exit code and last screen.");

        // The listeners hear of the end while the terminal is still the current one, and this check runs on another
        // thread. The next read takes its turn after the controller has let the terminal go.
        var reading = controller.ReadEndAsync(session.Id);
        var asked = await peer.ReceiveAsync("terminal.end", ct);
        Check(controller.Current is null && controller.Sessions.Count == 0, "The ended terminal stayed attached.");
        await peer.ReplyAsync(asked, ct, end: new(answer));
        Check((await reading.WaitAsync(ct))?.ExitCode == 255, "The end of a terminal that nothing reads was not asked for.");
        Console.WriteLine("PASS an ended terminal reports its exit code and last screen and outlasts an early list");
    }

    // A program can end between any two calls of its start.
    private static async Task CallsAboutAnEndedTerminalAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = limit.Token;
        var session = new SessionInfo(Guid.NewGuid(), "claude", 123, 456, 1, false, false);
        var answer = new SessionEnd(session.Id, "claude", SessionEndReason.Exited, 1, 100, null);
        using var peer = new SessionReconnectChecks.Peer(Guid.NewGuid());
        await using var controller = new SessionController(new SessionConnection(token => peer.OpenAsync(null, token)));
        var failures = new List<string>();
        controller.Reported += (text, _, _) => failures.Add(text);

        var connecting = controller.StartAsync();
        await peer.InventoryAsync(session, ct);
        await connecting.WaitAsync(ct);
        var attaching = controller.AttachAsync(session.Id);
        await peer.ReplyAsync(await peer.ReceiveAsync("attach", ct), ct, error: SessionErrorCodes.SessionMissing);
        await peer.ReplyAsync(await peer.ReceiveAsync("terminal.end", ct), ct, end: new(answer));
        await attaching.WaitAsync(ct);
        Check(controller.Current is null && failures.Count == 0,
            "Attaching an ended terminal raised a failure: " + string.Join(" ", failures));
        Console.WriteLine("PASS a terminal that ended during its start raises no failure");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
