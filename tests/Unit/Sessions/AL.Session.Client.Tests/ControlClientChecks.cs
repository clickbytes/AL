using System.IO.Pipes;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Session.Transport;
using Modules;

internal static class ControlClientChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ct = limit.Token;
        var name = $"al-control-{Guid.NewGuid():N}";
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var control = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        using var data = new NamedPipeClientStream(".", $"{name}-unused", PipeDirection.InOut);
        var connected = server.WaitForConnectionAsync(ct);
        await control.ConnectAsync(ct);
        await connected;

        var generation = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var id = Guid.NewGuid();
        var session = new SessionInfo(id, "fake", 12, 123, 6, true, false);
        var hello = new Reply(Guid.NewGuid(), generation, clientId);
        await using var client = new SessionClient(new(control, default), new(data, default), hello);
        IClient<ListSessions, SessionInfo[]> list = client;
        IClient<AttachSession, SessionInfo> attach = client;
        IClient<TakeSession, SessionInfo> take = client;
        IClient<ClaimSession, SessionInfo> claim = client;
        IClient<DetachSession, SessionAcknowledgement> detach = client;
        IClient<CloseSession, SessionAcknowledgement> close = client;

        var ids = new HashSet<Guid>();
        async Task Exchange(string op, Guid target = default, long epoch = 0, string? error = null, bool empty = false)
        {
            var request = await Wire.ReadRequestAsync(server, ct);
            Check(request.RequestId != Guid.Empty && ids.Add(request.RequestId));
            Check(request == new Request(op, request.RequestId, generation, clientId, target, epoch, Sequence: ids.Count));
            var reply = new Reply(request.RequestId, generation, clientId, Error: error);
            if (error is null && !empty)
            {
                if (op == "list") reply = reply with { Sessions = [session] };
                if (op is "attach" or "claim" or "take") reply = reply with { Info = session };
            }
            await Wire.SendAsync(server, reply, ct);
        }

        foreach (var shorthand in new[] { false, true })
        {
            var listing = shorthand ? client.ListAsync(ct) : list.SendAsync(new(), ct);
            await Exchange("list");
            Check((await listing).Single() == session);

            var joining = shorthand ? client.AttachAsync(id, ct) : attach.SendAsync(new(id), ct);
            await Exchange("attach", id);
            Check(await joining == session);

            var taking = shorthand ? client.TakeAsync(id, 5, ct) : take.SendAsync(new(id, 5), ct);
            await Exchange("take", id, 5);
            Check(await taking == session);

            var claiming = shorthand ? client.ClaimAsync(id, 6, ct) : claim.SendAsync(new(id, 6), ct);
            await Exchange("claim", id, 6);
            Check(await claiming == session);

            Task leaving = shorthand ? client.DetachAsync(id, ct) : detach.SendAsync(new(id), ct);
            await Exchange("detach", id);
            await leaving;

            Task closing = shorthand ? client.CloseAsync(id, 6, ct) : close.SendAsync(new(id, 6), ct);
            await Exchange("close", id, 6);
            await closing;
        }

        // The next sequence must still be contiguous after a pre-cancelled control request.
        try
        {
            await close.SendAsync(new(id, 6), new CancellationToken(canceled: true));
            throw new InvalidOperationException("Cancelled close succeeded.");
        }
        catch (OperationCanceledException) { }

        var stale = close.SendAsync(new(id, 4), ct);
        await Exchange("close", id, 4, error: "stale_epoch");
        try { await stale; throw new InvalidOperationException("Stale lease accepted."); }
        catch (InvalidOperationException failure) when (failure.Message == "stale_epoch") { }

        var missing = attach.SendAsync(new(id), ct);
        await Exchange("attach", id, empty: true);
        try { await missing; throw new InvalidOperationException("Accepted missing session."); }
        catch (InvalidDataException failure) when (failure.Message == "missing_session") { }
        Check(!data.IsConnected);
        Console.WriteLine("PASS control calls and their shorthands use identical requests, control lane and failure mapping");
    }

    private static void Check(bool success)
    {
        if (!success) throw new InvalidOperationException("Unexpected control request or response.");
    }
}
