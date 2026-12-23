using System.IO.Pipes;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Session.Transport;

internal static class SessionReconnectChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = limit.Token;
        var generation = Guid.NewGuid();
        var session = new SessionInfo(Guid.NewGuid(), "cmd", 123, 456, 1, false, false);
        using var first = new Peer(generation);
        using var second = new Peer(generation);
        var opens = 0;
        var host = new SessionConnection(token => ++opens == 1
            ? first.OpenAsync(TimeSpan.FromSeconds(2), token)
            : second.OpenAsync(null, token));
        await using var controller = new SessionController(host);

        var connecting = controller.StartAsync();
        await first.InventoryAsync(session, ct);
        await connecting.WaitAsync(ct);
        await AttachAsync(controller, first, session, ct);

        var timedOut = controller.ReadResourcesAsync(session.Id, null, null, ct);
        await first.ReceiveAsync("resources", ct);
        var reconnecting = second.WaitConnectedAsync(ct);
        await Task.WhenAny(reconnecting, timedOut);
        if (!reconnecting.IsCompletedSuccessfully)
        {
            try { await timedOut; }
            catch (TimeoutException) { }
            throw new InvalidOperationException("The read timed out without starting a reconnect.");
        }
        await second.InventoryAsync(session, ct);
        try { await timedOut; throw new InvalidOperationException("The read was replayed after reconnecting."); }
        catch (TimeoutException) { }
        Check(opens == 2 && controller.Connected && controller.Generation == generation &&
            controller.Sessions.Single() == session, "The session inventory did not recover.");
        Check(controller.Current is null && !controller.CanWrite, "An old session lease survived reconnect.");

        await AttachAsync(controller, second, session, ct);
        Check(!controller.CanWrite, "Reattaching an observer took control.");
        var snapshot = TerminalResourceSnapshot.Unsupported with { LocalCpuBasisPoints = ResourceReading<int>.Known(250) };
        var reading = controller.ReadResourcesAsync(session.Id, null, null, ct);
        var request = await second.ReceiveAsync("resources", ct);
        await second.ReplyAsync(request, ct, resources: snapshot);
        Check(await reading == snapshot, "A new resource read failed after reconnect.");
        Console.WriteLine("PASS resource timeout retires the lane and reconnects without replay or writer acquisition");
    }

    private static async Task AttachAsync(SessionController controller, Peer peer, SessionInfo session, CancellationToken ct)
    {
        var attaching = controller.AttachAsync(session.Id);
        var request = await peer.ReceiveAsync("attach", ct);
        await peer.ReplyAsync(request, ct, session: session);
        await attaching.WaitAsync(ct);
        Check(controller.Current == session, "The test terminal did not attach.");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }

    internal sealed class Peer(Guid generation) : IDisposable
    {
        private readonly (string Name, NamedPipeServerStream Pipe) control = CreateServer();
        private readonly (string Name, NamedPipeServerStream Pipe) data = CreateServer();
        private readonly Guid client = Guid.NewGuid();
        private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Task WaitConnectedAsync(CancellationToken ct) => ready.Task.WaitAsync(ct);

        internal async Task<Connection> OpenAsync(TimeSpan? timeout, CancellationToken ct)
        {
            var controlPipe = await OpenPipeAsync(control, ct);
            try
            {
                var dataPipe = await OpenPipeAsync(data, ct);
                var hello = new Reply(Guid.NewGuid(), generation, client);
                var connection = new Connection(new SessionClient(new(controlPipe, default, timeout), new(dataPipe, default), hello));
                ready.TrySetResult();
                return connection;
            }
            catch { controlPipe.Dispose(); throw; }
        }

        internal async Task InventoryAsync(SessionInfo session, CancellationToken ct)
        {
            var shells = await ReceiveAsync("shells", ct);
            await ReplyAsync(shells, ct, shells: ["cmd"]);
            var list = await ReceiveAsync("list", ct);
            await ReplyAsync(list, ct, sessions: [session]);
        }

        internal async Task<Request> ReceiveAsync(string op, CancellationToken ct)
        {
            await WaitConnectedAsync(ct);
            var request = await Wire.ReadRequestAsync(control.Pipe, ct);
            Check(request.Op == op, $"Expected {op}, received {request.Op}.");
            return request;
        }

        internal Task ReplyAsync(Request request, CancellationToken ct, SessionInfo? session = null,
            SessionInfo[]? sessions = null, string[]? shells = null, TerminalResourceSnapshot? resources = null,
            int? agentVersion = null, SessionProfile[]? profiles = null, string? error = null) =>
            Wire.SendAsync(control.Pipe, new Reply(request.RequestId, generation, client, error, Info: session,
                Sessions: sessions, Shells: shells, Resources: resources, AgentVersion: agentVersion,
                Profiles: profiles), ct);

        private static (string Name, NamedPipeServerStream Pipe) CreateServer()
        {
            var name = $"al-reconnect-{Guid.NewGuid():N}";
            return (name, new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly));
        }

        private static async Task<NamedPipeClientStream> OpenPipeAsync((string Name, NamedPipeServerStream Pipe) server,
            CancellationToken ct)
        {
            var pipe = new NamedPipeClientStream(".", server.Name, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await Task.WhenAll(server.Pipe.WaitForConnectionAsync(ct), pipe.ConnectAsync(ct));
                return pipe;
            }
            catch { pipe.Dispose(); throw; }
        }

        public void Dispose()
        {
            control.Pipe.Dispose();
            data.Pipe.Dispose();
        }
    }
}
