using System.IO.Pipes;
using System.Reflection;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Session.Transport;
using Avalonia.Threading;

/// <summary>
/// Stands in for the session host: it replaces how a controller opens its connection, and answers the inventory.
/// <see cref="Answers"/> adds terminals.
/// </summary>
internal sealed class SubstituteSessionHost : IDisposable
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private readonly CancellationTokenSource limit = new(CheckLimits.Hang * 3);
    private readonly List<NamedPipeServerStream> pipes = [];
    private readonly List<SessionController> served = [];
    private readonly Guid generation = Guid.NewGuid();

    /// <summary>Answers a request before the inventory does. Null leaves it to the inventory.</summary>
    internal Func<Request, Reply, Task<Reply?>>? Answers { get; set; }

    internal string[] Shells { get; init; } = ["cmd"];

    /// <summary>Told when a connection of a client closes, so that what it held can be freed as a host does.</summary>
    internal Action<Guid>? Left { get; set; }

    /// <summary>A new connection is refused with what this returns.</summary>
    internal Func<Exception?>? Refusal { get; set; }

    /// <summary>Answers the domain query without the domains, which the client refuses.</summary>
    internal bool MalformedDomains { get; set; }

    /// <summary>The controller opens its connection here, or through <paramref name="open"/>.</summary>
    internal void Serve(SessionController controller, Func<CancellationToken, Task<Connection>>? open = null)
    {
        served.Add(controller);
        Replace(controller, open ?? OpenAsync);
    }

    internal static void Replace(SessionController controller, Func<CancellationToken, Task<Connection>> open)
    {
        var host = typeof(SessionController).GetField("host", Members)!.GetValue(controller)!;
        host.GetType().GetFields(Members)
            .Single(field => field.FieldType == typeof(Func<CancellationToken, Task<Connection>>)).SetValue(host, open);
    }

    internal static void Wait(Task task)
    {
        var deadline = DateTime.UtcNow + CheckLimits.Hang;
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
        var deadline = DateTime.UtcNow + CheckLimits.Hang;
        while (!done())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException(what);
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(1);
        }
    }

    internal async Task<Connection> OpenAsync(CancellationToken cancellation)
    {
        if (Refusal?.Invoke() is { } refused) throw refused;
        var client = Guid.NewGuid();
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
            if (index == 0 || Answers is not null) _ = Task.Run(() => AnswerAsync(server, client), limit.Token);
        }
        return new Connection((SessionClient)typeof(SessionClient).GetConstructors(Members).Single()
            .Invoke([lanes[0], lanes[1], new Reply(Guid.NewGuid(), generation, client)]));
    }

    private async Task AnswerAsync(NamedPipeServerStream control, Guid client)
    {
        try
        {
            while (true)
            {
                var request = await Wire.ReadRequestAsync(control, limit.Token);
                var reply = new Reply(request.RequestId, generation, client);
                var answer = Answers is { } add ? await add(request with { Client = client }, reply) : null;
                await Wire.SendAsync(control, answer ?? request.Op switch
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
                    "terminal.end" => reply with { End = new(null) },
                    _ => reply with { Error = SessionErrorCodes.UnknownOp }
                }, limit.Token);
            }
        }
        // An answer that throws IOException stands for a host that went away in the middle of a request.
        catch (IOException) { control.Dispose(); }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { }
        finally
        {
            if (!limit.IsCancellationRequested) Left?.Invoke(client);
        }
    }

    public void Dispose()
    {
        // A window closes in later turns of the dispatcher and asks for the list until then. A host that is already gone
        // would be a failure that no check declared.
        foreach (var controller in served) Wait(controller.DisposeAsync().AsTask());
        limit.Cancel();
        foreach (var pipe in pipes) pipe.Dispose();
    }
}
