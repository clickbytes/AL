using AL.Runtime.ConsoleApi;
using Modules;
using System.Text.Json.Serialization;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Text.Json;

namespace AL.Runtime.Broker;

internal static class BrokerClient
{
    [SupportedOSPlatform("windows")]
    internal static async Task<Reply> CallAsync(Endpoint endpoint, Request request, CancellationToken ct)
    {
        string name = request.Operation == "status" ? endpoint.StatusName : endpoint.Name;
        using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, Endpoint.Options);
        try { await pipe.ConnectAsync(100, ct); }
        catch (TimeoutException)
        {
            ct.ThrowIfCancellationRequested();
            var action = OwnerElection.Decide(OwnerElection.Inspect(endpoint), !request.Generation.HasValue);
            if (action == ConnectionAction.Start) OwnerProcess.Start(endpoint);
            else if (action != ConnectionAction.Wait) throw OwnerElection.Failure(action);
            try { await pipe.ConnectAsync(5000, ct); }
            catch (TimeoutException)
            {
                throw OwnerElection.Failure(OwnerElection.Decide(OwnerElection.Inspect(endpoint), false));
            }
        }

        // Never retry after connecting. A missing reply does not imply a failed operation.
        using var owner = endpoint.Authenticate(pipe);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        await Wire.WriteAsync(pipe, request, Wire.Json.Request, timeout.Token);
        var reply = await Wire.ReadAsync(pipe, Wire.Json.Reply, timeout.Token);
        Validate(request, reply, owner.Id);
        return reply;
    }

    private static readonly ResponseJson Strict = new(new JsonSerializerOptions(ResponseJson.Default.Options)
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 8
    });

    internal static void Validate(Request request, Reply reply, int peer)
    {
        if (reply.Instance != request.Instance || reply.OwnerPid != peer ||
            reply.Generation == Guid.Empty || reply.RequestId != request.RequestId)
            throw new ModuleError("invalid_reply");
        if (request.Generation.HasValue && request.Generation != reply.Generation)
            throw new ModuleError("stale_generation");
        if (reply.Error != null && reply.Result == null)
        {
            if (reply.Error is "unknown_peer" or "protocol_mismatch" or "wrong_instance" or
                "stale_generation" or "invalid_request" or "invalid_grid" or "timeout" or
                "not_admitted" or "access_denied" or "delivery_failed" or "module_stopped")
                throw new ModuleError(reply.Error);
            throw new ModuleError("invalid_reply");
        }
        if (reply.Error != null || reply.Result is not { ValueKind: JsonValueKind.Object } result)
            throw new ModuleError("invalid_reply");
        try
        {
            if (request is { Operation: "measure", Grid: { } grid } &&
                result.Deserialize(Strict.Measured) is { } m &&
                m.Cells == (long)grid.Columns * grid.Rows && m.Cells == m.Displayed) return;
            if (request.Operation == "status" && result.Deserialize(Strict.RuntimeStatus) is
                { Reflection: false, Capacity: > 0, Modules.Length: > 0 } status &&
                status.Protocol == request.Protocol && status.Modules.All(m => m != null &&
                    !string.IsNullOrEmpty(m.Id) && !string.IsNullOrEmpty(m.Version) &&
                    !string.IsNullOrEmpty(m.State))) return;
        }
        catch (JsonException) { }
        throw new ModuleError("invalid_reply");
    }
}
