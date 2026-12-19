using System.IO.Pipes;
using System.Runtime.Versioning;

namespace AL.Runtime.Broker;

internal static class BrokerClient
{
    [SupportedOSPlatform("windows")]
    internal static async Task<Reply> CallAsync(Endpoint endpoint, Request request, CancellationToken ct)
    {
        using var pipe = await BrokerConnector.ConnectAsync(endpoint, request, ct);
        return await ExchangeAsync(endpoint, pipe, request, ct);
    }

    [SupportedOSPlatform("windows")]
    internal static async Task<Reply> ExchangeAsync(Endpoint endpoint, NamedPipeClientStream pipe,
        Request request, CancellationToken ct)
    {
        // Never retry after connecting. A missing reply does not imply a failed operation.
        using var owner = endpoint.Authenticate(pipe);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        await Wire.WriteAsync(pipe, request, Wire.Json.Request, timeout.Token);
        var reply = await Wire.ReadAsync(pipe, Wire.Json.Reply, timeout.Token);
        Validate(request, reply, owner.Id);
        return reply;
    }

    internal static void Validate(Request request, Reply reply, int peer) =>
        BrokerReplyValidator.Validate(request, reply, peer);
}
