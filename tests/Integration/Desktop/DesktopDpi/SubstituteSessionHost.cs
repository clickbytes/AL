using System.IO.Pipes;
using System.Reflection;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Session.Transport;
using Avalonia.Threading;

/// <summary>
/// Stands in for the session host: it replaces how a controller opens its connection, and answers the inventory.
/// </summary>
internal sealed class SubstituteSessionHost : IDisposable
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private readonly CancellationTokenSource limit = new(TimeSpan.FromSeconds(60));
    private readonly List<NamedPipeServerStream> pipes = [];

    internal string[] Shells { get; init; } = ["cmd"];

    /// <summary>Answers the domain query without the domains, which the client refuses.</summary>
    internal bool MalformedDomains { get; set; }

    internal static void Replace(SessionController controller, Func<CancellationToken, Task<Connection>> open)
    {
        var host = typeof(SessionController).GetField("host", Members)!.GetValue(controller)!;
        host.GetType().GetFields(Members)
            .Single(field => field.FieldType == typeof(Func<CancellationToken, Task<Connection>>)).SetValue(host, open);
    }

    internal static void Wait(Task task)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (!task.IsCompleted && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(1);
        }
        if (!task.IsCompleted) throw new TimeoutException("The substitute host was not reached.");
        task.GetAwaiter().GetResult();
    }

    internal static void WaitUntil(Func<bool> done, string what)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (!done())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException(what);
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(1);
        }
    }

    internal async Task<Connection> OpenAsync(CancellationToken cancellation)
    {
        var (generation, client) = (Guid.NewGuid(), Guid.NewGuid());
        var lane = typeof(SessionClient).Assembly.GetType("AL.Session.Client.Lane", true)!;
        var lanes = new object[2];
        for (var index = 0; index < lanes.Length; index++)
        {
            var name = $"al-notices-{Guid.NewGuid():N}";
            var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            pipes.Add(server);
            var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await Task.WhenAll(server.WaitForConnectionAsync(cancellation), pipe.ConnectAsync(cancellation));
            lanes[index] = Activator.CreateInstance(lane, pipe, default((int, long)), null)!;
            if (index == 0) _ = Task.Run(() => AnswerAsync(server, generation, client), limit.Token);
        }
        return new Connection((SessionClient)typeof(SessionClient).GetConstructors(Members).Single()
            .Invoke([lanes[0], lanes[1], new Reply(Guid.NewGuid(), generation, client)]));
    }

    private async Task AnswerAsync(NamedPipeServerStream control, Guid generation, Guid client)
    {
        try
        {
            while (true)
            {
                var request = await Wire.ReadRequestAsync(control, limit.Token);
                var reply = new Reply(request.RequestId, generation, client);
                await Wire.SendAsync(control, request.Op switch
                {
                    "shells" => reply with { Shells = Shells },
                    "domains" when MalformedDomains => reply,
                    "domains" => reply with
                    {
                        RootSlotLimit = 8, RootReservedSlots = 0,
                        Domains = [new("local", 8, 0, 8), new("background", 4, 0, 4)]
                    },
                    "list" => reply with { Sessions = [] },
                    "terminal.programs" => reply with { Programs = [] },
                    "agent.sessions" => reply with { Profiles = [] },
                    _ => reply with { Error = SessionErrorCodes.UnknownOp }
                }, limit.Token);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
    }

    public void Dispose()
    {
        limit.Cancel();
        foreach (var pipe in pipes) pipe.Dispose();
    }
}
