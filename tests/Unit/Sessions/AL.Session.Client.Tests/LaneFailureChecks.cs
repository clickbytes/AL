using System.IO.Pipes;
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
        catch (IOException) { }
        try { await OpenExchange(); throw new Exception("Expected the lane to stay closed."); }
        catch (SessionLaneClosedException) { }
        Console.WriteLine("PASS typed reply refusals keep the channel open and partial exchanges retire it");
    }
}
