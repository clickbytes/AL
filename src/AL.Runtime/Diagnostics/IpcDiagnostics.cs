using AL.Runtime.Broker;
using AL.Runtime.Modules;
using Modules;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AL.Runtime.Diagnostics;

internal sealed record DiagnosticStep(string Error, int Before, int AfterDenial, int AfterControl);
internal sealed record DiagnosticResult(Guid Generation, DiagnosticStep[] Checks);

[JsonSerializable(typeof(DiagnosticResult))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal partial class DiagnosticJson : JsonSerializerContext;

// Fixed offline check of this executable. No caller-supplied address or bytes.
// A private pipe pair is connected and verified inside this process before use.
[SupportedOSPlatform("windows")]
internal static class IpcDiagnostics
{
    internal static async Task<string> RunAsync(CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        var endpoint = new Endpoint(Guid.NewGuid());
        await using var host = RuntimeFactory.Create();
        await host.StartAsync(limit.Token);
        var display = host.Get<DisplayModule>(RuntimeFactory.Display);
        await using var session = new BrokerSession(endpoint.Instance, host);
        using var peers = new PeerRegistry(session.Policy);
        var checks = new List<DiagnosticStep>();
        foreach (var error in new[] { "invalid_json", "frame_size", "unknown_peer" })
        {
            int before = display.Last;
            await CheckAsync(endpoint, session, peers, error, 0, limit.Token);
            int after = display.Last;
            Require(before == after && session.IsIdle);
            int marker = checks.Count + 1;
            await CheckAsync(endpoint, session, peers, null, marker, limit.Token);
            Require(display.Last == marker && session.IsIdle);
            checks.Add(new(error, before, after, display.Last));
        }
        return JsonSerializer.Serialize(new DiagnosticResult(session.Generation, checks.ToArray()),
            DiagnosticJson.Default.DiagnosticResult);
    }

    private static async Task CheckAsync(Endpoint endpoint, BrokerSession session, PeerRegistry registry,
        string? expected, int marker, CancellationToken ct)
    {
        string address = $"AL-check-{Guid.NewGuid():N}";
        using var receiver = new NamedPipeServerStream(address, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, Endpoint.Options, Wire.Limit + 4, Wire.Limit + 4);
        using var sender = new NamedPipeClientStream(".", address, PipeDirection.InOut, Endpoint.Options);
        var accept = receiver.WaitForConnectionAsync(ct);
        await sender.ConnectAsync(ct);
        await accept;
        using var owner = endpoint.Authenticate(sender);
        Require(owner.Id == Environment.ProcessId);
        var peer = registry.Enroll(endpoint.Authenticate(receiver));
        Require(peer.ProcessId == owner.Id);

        var request = new Request(BrokerSession.Version, endpoint.Instance, session.Generation,
            Guid.NewGuid(), expected == "unknown_peer" ? 0 : peer.ProcessId, "measure",
            new(expected is null ? marker : 31, 1), BrokerSession.MaxBudgetMs);
        if (expected == "invalid_json")
            await sender.WriteAsync(new byte[] { 1, 0, 0, 0, (byte)'{' }, ct);
        else if (expected == "frame_size")
            await sender.WriteAsync(BitConverter.GetBytes(Wire.Limit + 1), ct);
        else
            await Wire.WriteAsync(sender, request, Wire.Json.Request, ct);

        try { await BrokerExchange.RunAsync(receiver, session, () => peer, false, ct); }
        catch (ModuleError e) when (expected is "invalid_json" or "frame_size" && e.Message == expected)
        {
            // Invalid frames produce no response. Check the client sees EOF.
            receiver.Dispose();
            Require(await sender.ReadAsync(new byte[1], ct) == 0);
            return;
        }

        Require(expected is null or "unknown_peer");
        var reply = await Wire.ReadAsync(sender, Wire.Json.Reply, ct);
        Require(reply.Error == expected);
        try { BrokerClient.Validate(request, reply, owner.Id); }
        catch (ModuleError e) when (expected == "unknown_peer" && e.Message == expected) { return; }
        Require(expected is null);
    }

    private static void Require(bool valid)
    {
        if (!valid) throw new ModuleError("diagnostic_failed");
    }
}
