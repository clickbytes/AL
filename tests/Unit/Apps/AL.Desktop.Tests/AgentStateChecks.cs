using System.IO.Pipes;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Session.Transport;

/// <summary>What a terminal shows about its agent, and how the list of program states reaches the windows.</summary>
internal static class AgentStateChecks
{
    internal static async Task RunAsync()
    {
        CheckMapping();
        CheckStore();
        await CheckControllerAsync();
        Console.WriteLine("PASS agent state mapping, priority, seen runs, several windows, old host and lost connection");
    }

    private static void CheckMapping()
    {
        Check(Status(ProgramState.Idle) is null, "An idle program shows nothing.");
        Check(Status(ProgramState.Working)?.Text == "Working" && Status(ProgramState.Done)?.Text == "Done" &&
            Status(ProgramState.Error)?.Text == "Failed", "Working, done and failed texts.");
        foreach (var (block, text) in new (ProgramBlock?, string)[]
        {
            (ProgramBlock.Permission, "Waiting for permission"), (ProgramBlock.Question, "Waiting for an answer"),
            (ProgramBlock.Auth, "Waiting for sign-in"), (null, "Waiting for you")
        })
            Check(Status(ProgramState.Blocked, block)?.Text == text, "Blocked text: " + text);
        Check(AgentStatus.From(new(ProgramState.Working, null, 40, "claude", 1))!.Description == "Working · claude",
            "The program name is the only reported text.");

        var waiting = Status(ProgramState.Blocked, ticks: 30)!;
        var failed = Status(ProgramState.Error, ticks: 20)!;
        var working = Status(ProgramState.Working, ticks: 10)!;
        var done = Status(ProgramState.Done, ticks: 5)!;
        Check(AgentStatus.Urgent([done, working, failed, waiting]) == waiting &&
            AgentStatus.Urgent([done, null, working, failed]) == failed &&
            AgentStatus.Urgent([done, working]) == working && AgentStatus.Urgent([done]) == done &&
            AgentStatus.Urgent([null]) is null, "A tab shows Waiting, Failed, Working, then Done.");
    }

    private static void CheckStore()
    {
        var states = new AgentStates();
        var changes = 0;
        states.Changed += () => changes++;
        object first = new(), second = new();
        Guid one = Guid.NewGuid(), two = Guid.NewGuid();
        Check(states.Reported is null, "Nothing is known before a list arrives.");

        states.Report(first, []);
        Check(states.Reported is { Count: 0 } && changes == 1, "An empty first list is knowledge and is announced.");
        states.Report(first, [Program(one, ProgramState.Blocked, 20), Program(two, ProgramState.Done, 10)]);
        states.Report(second, [Program(one, ProgramState.Blocked, 20), Program(two, ProgramState.Done, 10)]);
        Check(changes == 2, "A second window with the same list announces nothing.");
        states.Report(second, [Program(one, ProgramState.Working, 30), Program(two, ProgramState.Done, 10)]);
        Check(states.Find(one)?.State == AgentDisplayState.Working && changes == 3, "The newest report wins.");

        states.MarkSeen(one);
        Check(states.Find(one) is not null && changes == 3, "Seeing a running terminal keeps its state.");
        states.MarkSeen(two);
        states.MarkSeen(two);
        Check(states.Find(two) is null && changes == 4, "A finished run shows nothing once seen.");
        states.Report(first, [Program(two, ProgramState.Done, 10)]);
        Check(states.Find(two) is null, "The same finished run stays seen.");
        states.Report(first, [Program(two, ProgramState.Done, 40)]);
        Check(states.Find(two)?.State == AgentDisplayState.Done, "A later finished run is shown again.");

        states.Report(first, [Program(two, ProgramState.Blocked, 50), Program(one, ProgramState.Blocked, 60)]);
        Check(states.Waiting().SequenceEqual([two, one]), "The longest waiting terminal comes first.");
        states.Report(first, null);
        Check(states.Reported is not null && states.Find(one)?.State == AgentDisplayState.Working,
            "A window that lost its list leaves what the other one knows.");
        states.Report(second, null);
        Check(states.Reported is null && states.Find(one) is null && states.Waiting().Count == 0,
            "Without any list the states are unknown.");
    }

    private static async Task CheckControllerAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var names = (Control: $"al-states-{Guid.NewGuid():N}", Data: $"al-states-{Guid.NewGuid():N}");
        var generation = Guid.NewGuid();
        var client = Guid.NewGuid();
        var session = Guid.NewGuid();
        using var control = Server(names.Control);
        using var data = Server(names.Data);
        var opens = 0;
        // The answer of the host to the next requests for program states.
        Func<Reply, Reply> programs = reply => reply with { Programs = [Program(session, ProgramState.Blocked, 1)] };

        async Task<Connection> OpenAsync(CancellationToken ct)
        {
            if (++opens > 1) throw new IOException("The test host is gone.");
            var controlPipe = await ConnectAsync(control, names.Control, ct);
            var dataPipe = await ConnectAsync(data, names.Data, ct);
            return new Connection(new SessionClient(new(controlPipe, default), new(dataPipe, default),
                new Reply(Guid.NewGuid(), generation, client)));
        }

        var requests = 0;
        var host = Task.Run(async () =>
        {
            await control.WaitForConnectionAsync(limit.Token);
            await data.WaitForConnectionAsync(limit.Token);
        }, limit.Token);
        await using var controller = new SessionController(new SessionConnection(OpenAsync));
        var reports = new List<IReadOnlyList<SessionProgram>?>();
        controller.ProgramsReported = reports.Add;

        using var serving = CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
        var server = Task.Run(async () =>
        {
            await host;
            try
            {
                while (true)
                {
                    var request = await Wire.ReadRequestAsync(control, serving.Token);
                    var reply = new Reply(request.RequestId, generation, client);
                    if (request.Op == "terminal.programs") requests++;
                    await Wire.SendAsync(control, request.Op switch
                    {
                        "shells" => reply with { Shells = ["cmd"] },
                        "list" => reply with { Sessions = [] },
                        "terminal.programs" => programs(reply),
                        _ => reply with { Error = SessionErrorCodes.UnknownOp }
                    }, serving.Token);
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
        }, limit.Token);

        await controller.StartAsync();
        await controller.RefreshListAsync();
        Check(requests == 1 && reports.Single()!.Single().SessionId == session, "One request for each list.");

        programs = reply => reply with { Error = "busy" };
        await controller.RefreshListAsync();
        await controller.RefreshListAsync();
        Check(reports.Count == 1, "A failed read keeps the previous list for a short time.");
        await controller.RefreshListAsync();
        Check(reports.Count == 2 && reports[^1] is null, "Repeated failures make the states unknown.");

        programs = reply => reply with { Error = SessionErrorCodes.UnknownOp };
        await controller.RefreshListAsync();
        Check(reports[^1] is { Count: 0 }, "An older host reports no states.");

        control.Dispose();
        data.Dispose();
        await controller.RefreshListAsync();
        Check(!controller.Connected && reports[^1] is null, "A lost connection makes the states unknown.");
        serving.Cancel();
        await server;
    }

    private static AgentStatus? Status(ProgramState state, ProgramBlock? block = null, long ticks = 1) =>
        AgentStatus.From(new(state, block, null, null, ticks));

    private static SessionProgram Program(Guid session, ProgramState state, long ticks) =>
        new(session, new(state, null, null, null, ticks));

    private static NamedPipeServerStream Server(string name) => new(name, PipeDirection.InOut, 1,
        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    private static async Task<NamedPipeClientStream> ConnectAsync(NamedPipeServerStream server, string name,
        CancellationToken ct)
    {
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(ct);
        return pipe;
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
