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
            catch (SessionConnectionException) { }
            throw new InvalidOperationException("The read timed out without starting a reconnect.");
        }
        await second.InventoryAsync(session, ct);
        var reattach = await second.ReceiveAsync("attach", ct);
        Check(reattach.Session == session.Id && controller.Current is null && !controller.CanWrite,
            "The old attachment survived while the new one was pending.");
        await second.ReplyAsync(reattach, ct, session: session);
        try { await timedOut; throw new InvalidOperationException("The read was replayed after reconnecting."); }
        catch (SessionConnectionException failure) when (failure.InnerException is TimeoutException) { }
        Check(opens == 2 && controller.Connected && controller.Generation == generation &&
            controller.Sessions.Single() == session, "The session inventory did not recover.");
        Check(controller.Current == session && !controller.CanWrite, "An observer did not reconnect read-only.");
        var snapshot = TerminalResourceSnapshot.Unsupported with { LocalCpuBasisPoints = ResourceReading<int>.Known(250) };
        var reading = controller.ReadResourcesAsync(session.Id, null, null, ct);
        var request = await second.ReceiveAsync("resources", ct);
        await second.ReplyAsync(request, ct, resources: snapshot);
        Check(await reading == snapshot, "A new resource read failed after reconnect.");
        Console.WriteLine("PASS resource timeout retires the lane and reconnects without replay or writer acquisition");
        await RefusedConnectionAsync();
    }

    // A host at its client limit answers "hello" with a refusal, at the start and on a reconnect.
    private static async Task RefusedConnectionAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = limit.Token;
        var busy = SessionFailure.DescribeProtocol(SessionErrorCodes.HostBusy);
        var opens = 0;
        await using (var refused = new SessionController(new SessionConnection(_ =>
        {
            opens++;
            throw new SessionProtocolException(SessionErrorCodes.HostBusy);
        })))
        {
            var said = new List<(string, NoticeSeverity)>();
            refused.Reported += (text, severity, _) => said.Add((text, severity));
            await refused.StartAsync().WaitAsync(ct);
            Check(said.SequenceEqual([(busy, NoticeSeverity.Failure)]), "The window hears one failure.");
            Check(opens == 1 && !refused.Connected && refused.Message == busy, "A busy host must be explained once.");
        }

        using var peer = new Peer(Guid.NewGuid());
        var session = new SessionInfo(Guid.NewGuid(), "cmd", 123, 456, 1, false, false);
        opens = 0;
        await using var controller = new SessionController(new SessionConnection(token => ++opens == 1
            ? peer.OpenAsync(null, token)
            : throw new SessionProtocolException(SessionErrorCodes.HostBusy)));
        var connecting = controller.StartAsync();
        await peer.InventoryAsync(session, ct);
        await connecting.WaitAsync(ct);
        var reported = new List<NoticeSeverity>();
        controller.Reported += (_, severity, _) => reported.Add(severity);
        await controller.DevSimulateLossAsync().WaitAsync(ct);
        Check(reported.SequenceEqual([NoticeSeverity.Failure]), "A lost connection is one failure for the window.");
        Check(opens == 2 && !controller.Connected && controller.Message == busy,
            "A refused reconnect must say why, without trying again.");
        Console.WriteLine("PASS a busy host is explained on connect and reconnect without a retry loop");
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

        // The first screen of an attachment, which the writer needs before it may act.
        internal async Task FrameAsync(SessionInfo session, CancellationToken ct)
        {
            var request = await Wire.ReadRequestAsync(data.Pipe, ct);
            Check(request.Op == "read", $"Expected read, received {request.Op}.");
            await Wire.SendAsync(data.Pipe, new Reply(request.RequestId, generation, client, Info: session,
                Frame: new TerminalFrame(0, 80, 24, 0, 0, true, false, false, [], []), Signals: TerminalSignals.None), ct);
        }

        // One reply of the output reader, with a screen.
        internal async Task ViewAsync(SessionInfo session, TerminalFrame frame, CancellationToken ct)
        {
            var request = await Wire.ReadRequestAsync(data.Pipe, ct);
            Check(request.Op == "read", $"Expected read, received {request.Op}.");
            await Wire.SendAsync(data.Pipe, new Reply(request.RequestId, generation, client, Info: session,
                Frame: frame, Signals: TerminalSignals.None), ct);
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
            SessionProfile[]? profiles = null, string? error = null, SessionEndAnswer? end = null) =>
            Wire.SendAsync(control.Pipe, new Reply(request.RequestId, generation, client, error, Info: session,
                Sessions: sessions, Shells: shells, Resources: resources,
                Profiles: profiles, End: end), ct);

        // A reply with any payload.
        internal Task AnswerAsync(Request request, CancellationToken ct, Func<Reply, Reply> fill) =>
            Wire.SendAsync(control.Pipe, fill(new Reply(request.RequestId, generation, client)), ct);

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
