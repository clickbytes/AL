using AL.Desktop;
using AL.Session.Contracts;

internal static class SshLossChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = limit.Token;
        var session = new SessionInfo(Guid.NewGuid(), "ssh", 123, 456, 1, false, false);
        var ended = session with { Exited = true };
        var frame = new TerminalFrame(7, 80, 24, 0, 0, true, false, false, [], []);
        using var peer = new SessionReconnectChecks.Peer(Guid.NewGuid());
        await using var controller = new SessionController(new SessionConnection(token => peer.OpenAsync(null, token)));
        var dropped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        controller.Changed += () => { if (controller.ConnectionDropped) dropped.TrySetResult(); };

        var connecting = controller.StartAsync();
        await peer.InventoryAsync(session, ct);
        await connecting.WaitAsync(ct);
        var attaching = controller.AttachAsync(session.Id);
        await peer.ReplyAsync(await peer.ReceiveAsync("attach", ct), ct, session: session);
        await attaching.WaitAsync(ct);

        // The list can overtake the reply that says why the session ended.
        var listing = controller.RefreshListAsync();
        await peer.ReplyAsync(await peer.ReceiveAsync("list", ct), ct, sessions: []);
        await listing.WaitAsync(ct);
        Check(controller.Sessions.Any(item => item.Id == session.Id),
            "A list removed an SSH session before its reader said why it ended.");

        await peer.SshViewAsync(ended, frame, SessionErrorCodes.SshTransportFailure, ct);
        await dropped.Task.WaitAsync(ct);
        Check(controller.Current is { Exited: true } && controller.Frame?.Offset == 7,
            "A lost SSH connection did not keep its last screen.");
        controller.ReleaseDropped();
        Check(controller.Current is null && !controller.ConnectionDropped, "The lost session was not released.");

        var reading = controller.ReadEndedSshAsync(session.Id);
        await peer.SshViewAsync(ended, frame, SessionErrorCodes.SshTransportFailure, ct);
        Check((await reading.WaitAsync(ct))?.EndReason == SessionErrorCodes.SshTransportFailure,
            "The end of a session that nothing reads was not asked for.");
        Console.WriteLine("PASS a lost SSH connection is reported, keeps its screen and outlasts an early list");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
