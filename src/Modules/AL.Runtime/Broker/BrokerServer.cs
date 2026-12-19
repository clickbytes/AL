using AL.Runtime.Authorization;
using Modules;
using System.IO.Pipes;
using System.Runtime.Versioning;

namespace AL.Runtime.Broker;

[SupportedOSPlatform("windows")]
internal static class BrokerServer
{
    internal static async Task RunAsync(Endpoint endpoint, TimeSpan idlePeriod, CancellationToken ct,
        bool controlled = false)
    {
        // Lifetime of this handle elects one owner. No thread-affine lock crosses await.
        using var owner = OwnerElection.TryRegister(endpoint);
        if (owner == null) return;
        await using var host = RuntimeFactory.Create();
        await host.StartAsync(ct);
        await using var session = new BrokerSession(endpoint.Instance, host);
        using var inputLifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var control = controlled ? OwnerPolicyInput.RunAsync(session, inputLifetime.Token) : Task.CompletedTask;
        try { await ListenAsync(endpoint, session, idlePeriod, ct); }
        finally
        {
            inputLifetime.Cancel();
            await control;
        }
    }

    internal static async Task ListenAsync(Endpoint endpoint, BrokerSession session, TimeSpan idlePeriod,
        CancellationToken ct)
    {
        using var peers = new PeerRegistry(session.Policy);
        await using var measurements = new PipeListener(endpoint.Name, ConnectionBudget.Measurements);
        await using var status = new PipeListener(endpoint.StatusName, ConnectionBudget.Status);
        var changes = new List<Task>(ConnectionBudget.Measurements + ConnectionBudget.Status);
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            changes.Clear();
            await measurements.PollAsync(changes, pipe => ServiceAsync(pipe, endpoint, peers, session, false, ct));
            await status.PollAsync(changes, pipe => ServiceAsync(pipe, endpoint, peers, session, true, ct));
            var changed = Task.WhenAny(changes);
            while (!changed.IsCompleted)
            {
                try { await changed.WaitAsync(idlePeriod, ct); }
                catch (TimeoutException)
                {
                    if (measurements.IsIdle && status.IsIdle && session.IsIdle) return;
                }
            }
        }
    }

    private static async Task ServiceAsync(NamedPipeServerStream pipe, Endpoint endpoint, PeerRegistry peers,
        BrokerSession session, bool statusOnly, CancellationToken ct)
    {
        using (pipe)
        {
            try
            {
                await BrokerExchange.RunAsync(pipe, session, () => peers.Enroll(endpoint.Authenticate(pipe)),
                    statusOnly, ct);
            }
            // One invalid, disconnected or silent peer cannot take down other clients.
            catch (Exception e) when (e is IOException or OperationCanceledException or ModuleError) { }
        }
    }
}
