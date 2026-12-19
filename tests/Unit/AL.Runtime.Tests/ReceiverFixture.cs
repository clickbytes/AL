using AL.Runtime.Authorization;
using AL.Runtime.Broker;
using System.IO.Pipes;
using System.Runtime.Versioning;

[SupportedOSPlatform("windows")]
internal sealed class ReceiverFixture : IAsyncDisposable
{
    private readonly CancellationTokenSource stop = new();
    private readonly Endpoint endpoint = new(Guid.NewGuid());
    private readonly Mutex registration;
    private readonly Task loop;
    private readonly BrokerSession session;
    private readonly PeerRegistry peers;
    private int staged;
    private int expired;
    internal int Staged => Volatile.Read(ref staged);
    internal int Expired => Volatile.Read(ref expired);
    internal Guid Generation => session.Generation;
    internal bool IsIdle => session.IsIdle;

    internal ReceiverFixture(AL.Runtime.Composition.ModuleHost host)
    {
        registration = OwnerElection.TryRegister(endpoint) ?? throw new Exception("Test owner unavailable");
        session = new BrokerSession(endpoint.Instance, host);
        peers = new PeerRegistry(session.Policy);
        loop = Drive();
    }

    // Only ordinary client operations against the private owner of this fixture.
    internal Task<Reply> Send(int value, CancellationToken ct)
    {
        if (loop.IsCompleted) throw new Exception("Receiver stopped", loop.Exception);
        var request = new Request(1, endpoint.Instance, Generation, Guid.NewGuid(), Environment.ProcessId,
            value == 0 ? "status" : "measure", value == 0 ? null : new(value, 1), 2000);
        return BrokerClient.CallAsync(endpoint, request, ct);
    }

    // Fixture-only decision taken when accepting the next complete request.
    internal volatile bool PauseReceiver;

    private async Task Drive()
    {
        await using var data = new PipeListener(endpoint.Name, ConnectionBudget.Measurements);
        await using var status = new PipeListener(endpoint.StatusName, ConnectionBudget.Status);
        var changes = new List<Task>();
        while (!stop.IsCancellationRequested)
        {
            changes.Clear();
            await data.PollAsync(changes, pipe => Serve(pipe, false, PauseReceiver));
            await status.PollAsync(changes, pipe => Serve(pipe, true, PauseReceiver));
            await Task.WhenAny(changes).WaitAsync(stop.Token);
        }
    }

    private async Task Serve(NamedPipeServerStream pipe, bool status, bool pause)
    {
        using (pipe)
        {
            AuthenticatedPeer peer = peers.Enroll(endpoint.Authenticate(pipe));
            if (peer.ProcessId != Environment.ProcessId) throw new Exception("Expected own process");
            if (!pause)
            {
                await BrokerExchange.RunAsync(pipe, session, () => peer, status, stop.Token);
                return;
            }

            // First fully read and validate the sender's complete frame on Windows.
            // Only the local delivery buffer injects a delay for the exchange.
            Request original = await Wire.ReadAsync(pipe, Wire.Json.Request, stop.Token);
            if (original.Generation != Generation || original.ClientPid != peer.ProcessId ||
                original.Operation != (status ? "status" : "measure"))
                throw new Exception("Unexpected fixture request");
            var bytes = await ExchangeBuffer.Encode(original, stop.Token);
            using var paused = new ExchangeBuffer(bytes[..1]);
            Interlocked.Increment(ref staged);
            try
            {
                await BrokerExchange.RunAsync(paused, session, () => peer, status, stop.Token);
                throw new Exception("Unexpectedly completed a paused read");
            }
            catch (OperationCanceledException e) when (e.CancellationToken.IsCancellationRequested &&
                !stop.IsCancellationRequested && paused.Length == 0)
            {
                Interlocked.Increment(ref expired);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        try { await loop; }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        finally
        {
            peers.Dispose();
            registration.Dispose();
            stop.Dispose();
            await session.DisposeAsync();
        }
    }
}
