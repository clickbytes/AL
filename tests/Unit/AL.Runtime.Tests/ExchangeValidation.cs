using AL.Runtime;
using AL.Runtime.Authorization;
using AL.Runtime.Broker;
using AL.Runtime.Modules;
using Modules;
using System.Buffers.Binary;

internal static class ExchangeValidation
{
    internal static async Task Run(CancellationToken ct)
    {
        Guid instance = Guid.NewGuid();
        await using var host = RuntimeFactory.Create();
        await host.StartAsync(ct);
        await using var session = new BrokerSession(instance, host);
        var display = host.Get<DisplayModule>(RuntimeFactory.Display);
        var peer = new AuthenticatedPeer(7, 100);
        var readOnly = new AuthenticatedPeer(8, 200);
        session.Policy.Bootstrap(peer, BrokerPermission.Status | BrokerPermission.Measure);
        session.Policy.Bootstrap(readOnly, BrokerPermission.Status);
        var measure = new Request(BrokerSession.Version, instance, session.Generation, Guid.NewGuid(),
            peer.ProcessId, "measure", new(31, 1), 1500);
        int published = 0;

        await Control(delayMs: 750);
        (Request Request, AuthenticatedPeer Peer, string Error)[] denied =
        [
            (measure with { ClientPid = 9 }, peer, "unknown_peer"),
            (measure with { Protocol = BrokerSession.Version + 1 }, peer, "protocol_mismatch"),
            (measure with { Generation = Guid.NewGuid() }, peer, "stale_generation"),
            (measure with { ClientPid = readOnly.ProcessId }, readOnly, "access_denied")
        ];
        foreach (var (fixture, identity, error) in denied)
        {
            var request = fixture with { RequestId = Guid.NewGuid() };
            Reply reply = await Exchange(request, identity, statusOnly: false);
            Require(reply.Error == error && reply.Result == null, $"reply for {error}");
            Require(reply.Instance == instance && reply.Generation == session.Generation &&
                reply.RequestId == request.RequestId && reply.OwnerPid == Environment.ProcessId,
                $"correlation for {error}");
            await CheckRecovery(error);
        }

        await Discard(await ExchangeBuffer.Encode(measure, ct), true, "invalid_request");
        await Discard(Frame(1, [(byte)'{']), false, "invalid_json");
        await Discard(Frame(0, []), false, "frame_size");
        await Discard(Frame(Wire.Limit + 1, []), false, "frame_size");
        Console.WriteLine("PASS delayed framed measurement, correlated refusals, empty failed exchanges and recovery");

        async Task<Reply> Exchange(Request request, AuthenticatedPeer identity, bool statusOnly, int delayMs = 0)
        {
            using var buffer = new ExchangeBuffer(await ExchangeBuffer.Encode(request, ct), delayMs);
            await BrokerExchange.RunAsync(buffer, session, () => identity, statusOnly, ct);
            return await buffer.Response(ct);
        }

        async Task Control(int delayMs = 0)
        {
            var request = measure with { RequestId = Guid.NewGuid(), Grid = new(published + 1, 1) };
            var reply = await Exchange(request, peer, statusOnly: false, delayMs: delayMs);
            BrokerClient.Validate(request, reply, Environment.ProcessId);
            published++;
            Require(display.Last == published && session.IsIdle, "successful measurement display");
        }

        async Task CheckRecovery(string error)
        {
            Require(display.Last == published && session.IsIdle, $"effect after {error}");
            var status = measure with
            {
                RequestId = Guid.NewGuid(), ClientPid = readOnly.ProcessId, Operation = "status", Grid = null
            };
            BrokerClient.Validate(status, await Exchange(status, readOnly, statusOnly: true), Environment.ProcessId);
            await Control();
        }

        async Task Discard(byte[] frame, bool statusOnly, string error)
        {
            using var buffer = new ExchangeBuffer(frame);
            try
            {
                await BrokerExchange.RunAsync(buffer, session, () => peer, statusOnly, ct);
                throw new InvalidOperationException($"Expected {error} from exchange.");
            }
            catch (ModuleError e) when (e.Message == error)
            {
                Require(buffer.Length == 0, $"unexpected reply for {error}");
            }
            await CheckRecovery(error);
        }
    }

    private static byte[] Frame(int length, byte[] payload)
    {
        byte[] frame = new byte[4 + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, length);
        payload.CopyTo(frame, 4);
        return frame;
    }

    private static void Require(bool condition, string invariant)
    {
        if (!condition)
            throw new InvalidOperationException($"Exchange validation failed: {invariant}.");
    }
}
