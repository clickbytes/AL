using AL.Runtime.Authorization;
using Modules;

namespace AL.Runtime.Broker;

// A single framed exchange on a duplex stream. The transport owns its stream
// and supplies the trusted identity lookup. Its cost consumes the same deadline.
internal static class BrokerExchange
{
    internal static async Task RunAsync(Stream pipe, BrokerSession session,
        Func<AuthenticatedPeer> authenticate, bool statusOnly, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(ConnectionBudget.ServiceMilliseconds);
        var peer = authenticate();
        var message = await Wire.ReadAsync(pipe, Wire.Json.Request, limit.Token);
        if (message.Operation != (statusOnly ? "status" : "measure"))
            throw new ModuleError("invalid_request");
        var reply = await DispatchAsync(pipe, session, message, peer, limit.Token);
        await Wire.WriteAsync(pipe, reply, Wire.Json.Reply, limit.Token);
    }

    private static async Task<Reply> DispatchAsync(Stream pipe, BrokerSession session,
        Request message, AuthenticatedPeer peer, CancellationToken ct)
    {
        // This is a one-request connection. EOF means the caller left. A second
        // frame is also grounds to cancel the work and close without a reply.
        using var request = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var disconnect = pipe.ReadAsync(new byte[1], request.Token).AsTask();
        var work = session.HandleAsync(message, peer, request.Token);
        bool gone = await Task.WhenAny(disconnect, work) == disconnect;
        request.Cancel();
        try { await disconnect; }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (IOException) { gone = true; }
        var result = await work;
        if (gone) throw new IOException("Client left");
        return result;
    }
}
