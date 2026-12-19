using AL.Runtime;
using AL.Runtime.Authorization;
using AL.Runtime.Broker;
using AL.Runtime.ConsoleApi;
using Modules;
using System.Diagnostics;
using System.Runtime.Versioning;

[SupportedOSPlatform("windows")]
internal static class BrokerPolicyChecks
{
    private sealed class Controlled : IHandler<ReadMeasurement,Measured>
    {
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly List<int> Effects = [];

        public async Task<Measured> HandleAsync(ReadMeasurement request, CancellationToken ct)
        {
            int value = request.Grid.Columns * request.Grid.Rows;
            Effects.Add(value);
            if (value == 1)
            {
                Started.TrySetResult();
                await Release.Task.WaitAsync(ct);
            }
            return new(value, value);
        }
    }

    internal static async Task Run(CancellationToken ct)
    {
        var endpoint = new Endpoint(Guid.NewGuid());
        using var self = Process.GetCurrentProcess();
        var peer = new AuthenticatedPeer(self.Id, self.StartTime.ToUniversalTime().Ticks);
        await using var host = RuntimeFactory.Create();
        await host.StartAsync(ct);
        var handler = new Controlled();
        await using var session = new BrokerSession(endpoint.Instance, host, handler);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var listener = BrokerServer.ListenAsync(endpoint, session, TimeSpan.FromSeconds(5), lifetime.Token);
        Task<Reply> Send(int value) => BrokerClient.CallAsync(endpoint,
            new Request(1, endpoint.Instance, session.Generation, Guid.NewGuid(), self.Id,
                value == 0 ? "status" : "measure", value == 0 ? null : new(value, 1), 2000), ct);

        async Task Denied(Task<Reply> reply)
        {
            try { await reply; throw new Exception("Missing access denial"); }
            catch (ModuleError e) when (e.Message == "access_denied") { }
        }

        try
        {
            await Send(0);
            var active = Send(1);
            await handler.Started.Task.WaitAsync(ct);
            var queued = Send(2);
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                limit.CancelAfter(900);
                while (session.Outstanding != 2) await Task.Delay(1, limit.Token);
            }
            // The first operation has already begun. The second is waiting.
            session.Policy.Grant(peer, BrokerPermission.Status);
            await Send(0);
            await Denied(Send(3));
            session.Policy.Grant(peer, BrokerPermission.Measure);
            handler.Release.TrySetResult();
            await active;
            // Regrant must not revive the obsolete queued request.
            await Denied(queued);
            await Denied(Send(0));
            await Send(4);
            session.Policy.Revoke(peer);
            await Denied(Send(5));
            await Denied(Send(0));
            session.Policy.Grant(peer, BrokerPermission.Status);
            await Send(0);
            await Denied(Send(6));
            if (!handler.Effects.SequenceEqual([1,4]) || !session.IsIdle)
                throw new Exception("Unauthorized side effect or work retained");
            Console.WriteLine("PASS named pipe reconnect, revocation and regrant, 6 denied, effects=1,4");
        }
        finally
        {
            handler.Release.TrySetResult();
            lifetime.Cancel();
            try { await listener; }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        }
    }
}
