using System.IO.Pipes;
using System.Text.Json;
using AL.Session.Client;
using AL.Session.Transport;

internal static class LaneFailureChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var ct = limit.Token;
        var name = $"al-lane-failure-{Guid.NewGuid():N}";
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        var ready = server.WaitForConnectionAsync(ct);
        await pipe.ConnectAsync(ct);
        await ready;
        using var lane = new Lane(pipe, default);
        var generation = Guid.NewGuid();
        var client = Guid.NewGuid();
        Task<Reply> OpenExchange() => lane.CallAsync(new Request("list", Guid.NewGuid(), generation, client, default, 0), ct);

        var refusal = OpenExchange();
        var request = await Wire.ReadRequestAsync(server, ct);
        await Wire.SendAsync(server, new Reply(request.RequestId, generation, client, Error: "unknown_op"), ct);
        try { await refusal; throw new Exception("Expected a typed v1 refusal."); }
        catch (SessionProtocolException failure) when (failure.Code == "unknown_op" && failure.Message == "unknown_op") { }

        var success = OpenExchange();
        request = await Wire.ReadRequestAsync(server, ct);
        await Wire.SendAsync(server, new Reply(request.RequestId, generation, client), ct);
        await success;

        var partial = OpenExchange();
        await Wire.ReadRequestAsync(server, ct);
        server.Dispose();
        try { await partial; throw new Exception("Expected the broken exchange to fail."); }
        catch (SessionConnectionException failure) when (failure.InnerException is IOException) { }
        try { await OpenExchange(); throw new Exception("Expected the lane to stay closed."); }
        catch (SessionLaneClosedException) { }
        Console.WriteLine("PASS typed reply refusals keep the channel open and partial exchanges retire it");

        await BrokenAsync<TimeoutException>((_, _, _) => Task.CompletedTask, TimeSpan.FromMilliseconds(100), ct);
        await BrokenAsync<InvalidDataException>((peer, _, token) =>
            Wire.SendAsync(peer, new Reply(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), token), null, ct);
        await BrokenAsync<JsonException>((peer, _, token) =>
            peer.WriteAsync(new byte[] { 1, 0, 0, 0, (byte)'{' }, token).AsTask(), null, ct);
        await CancelledAsync(ct);
        Console.WriteLine("PASS a timeout and a malformed reply are broken exchanges, a caller's cancellation is not");
        await ElectionAsync(ct);
        Console.WriteLine("PASS wrapped exchange failures keep the retry rules of the handshake");
    }

    // The peer answers one request in the given way; the caller must learn that the exchange broke off.
    private static async Task BrokenAsync<TCause>(Func<NamedPipeServerStream, Request, CancellationToken, Task> answer,
        TimeSpan? budget, CancellationToken ct) where TCause : Exception
    {
        var (server, lane) = await PairAsync(budget, ct);
        using (server)
        using (lane)
        {
            var exchange = lane.CallAsync(new Request("list", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), ct);
            await answer(server, await Wire.ReadRequestAsync(server, ct), ct);
            try { await exchange; throw new Exception($"Expected {typeof(TCause).Name}."); }
            catch (SessionConnectionException failure) when (failure.InnerException is TCause) { }
            if (!lane.IsClosed) throw new Exception("A broken exchange left the lane open.");
        }
    }

    private static async Task CancelledAsync(CancellationToken ct)
    {
        var (server, lane) = await PairAsync(null, ct);
        using (server)
        using (lane)
        using (var caller = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            var exchange = lane.CallAsync(new Request("list", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), caller.Token);
            await Wire.ReadRequestAsync(server, ct);
            await caller.CancelAsync();
            try { await exchange; throw new Exception("Expected the cancellation."); }
            catch (OperationCanceledException) { }
            if (!lane.IsClosed) throw new Exception("A cancelled exchange left the lane open.");
        }
    }

    private static async Task<(NamedPipeServerStream, Lane)> PairAsync(TimeSpan? budget, CancellationToken ct)
    {
        var name = $"al-lane-failure-{Guid.NewGuid():N}";
        var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await Task.WhenAll(server.WaitForConnectionAsync(ct), pipe.ConnectAsync(ct));
        return (server, new Lane(pipe, default, budget));
    }

    private static async Task ElectionAsync(CancellationToken ct)
    {
        static SessionConnectionException Broken(Exception cause) => new("broken", cause);
        await Attempts(Broken(new EndOfStreamException()), 2);
        await Attempts(Broken(new InvalidDataException("wrong_reply")), 1);
        await Attempts(new SessionProtocolException("host_busy"), 1);
        // A time limit does not use up the one retry that an IO failure has.
        var calls = 0;
        var result = await OwnerConnection.OpenAsync(() => true, () => { }, _ => ++calls switch
        {
            1 or 2 => throw Broken(new TimeoutException()),
            3 => throw Broken(new IOException()),
            _ => Task.FromResult(calls)
        }, ct);
        if (result != 4) throw new Exception("A time limit counted as an IO failure.");

        async Task Attempts(Exception reason, int expected)
        {
            var attempts = 0;
            try
            {
                await OwnerConnection.OpenAsync<int>(() => true, () => { }, _ => { attempts++; throw reason; }, ct);
                throw new Exception("accepted");
            }
            catch (Exception failure) when (ReferenceEquals(failure, reason)) { }
            if (attempts != expected) throw new Exception($"Expected {expected} attempts, got {attempts}.");
        }
    }
}
