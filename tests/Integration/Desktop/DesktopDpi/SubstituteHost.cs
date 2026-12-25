using System.IO.Pipes;
using System.Reflection;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Transport;

/// <summary>A session host of two pipes in this process: the check decides every answer of its control lane.</summary>
internal sealed class SubstituteHost : IDisposable
{
    private readonly (string Control, string Data) names = ($"al-substitute-{Guid.NewGuid():N}", $"al-substitute-{Guid.NewGuid():N}");
    private readonly NamedPipeServerStream control;
    private readonly NamedPipeServerStream data;
    private readonly CancellationTokenSource lifetime;
    private readonly Task serving;
    private readonly (Guid Generation, Guid Client) identity = (Guid.NewGuid(), Guid.NewGuid());

    /// <param name="answer">Completes the reply to one request.</param>
    internal SubstituteHost(Func<Request, Reply, CancellationToken, Task<Reply>> answer, TimeSpan limit)
    {
        lifetime = new CancellationTokenSource(limit);
        control = Server(names.Control);
        data = Server(names.Data);
        serving = Task.Run(() => ServeAsync(answer));
    }

    /// <summary>The connection that the Desktop client uses, as <c>SessionConnection</c> opens it.</summary>
    internal async Task<Connection> ConnectAsync(CancellationToken ct)
    {
        var lanes = new object[2];
        var lane = typeof(SessionClient).Assembly.GetType("AL.Session.Client.Lane", true)!;
        var index = 0;
        foreach (var name in (string[])[names.Control, names.Data])
        {
            var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(ct);
            lanes[index++] = Activator.CreateInstance(lane, pipe, default((int, long)), null)!;
        }
        return new Connection((SessionClient)typeof(SessionClient)
            .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single()
            .Invoke([lanes[0], lanes[1], new Reply(Guid.NewGuid(), identity.Generation, identity.Client)]));
    }

    private async Task ServeAsync(Func<Request, Reply, CancellationToken, Task<Reply>> answer)
    {
        try
        {
            await control.WaitForConnectionAsync(lifetime.Token);
            await data.WaitForConnectionAsync(lifetime.Token);
            while (true)
            {
                var request = await Wire.ReadRequestAsync(control, lifetime.Token);
                var reply = new Reply(request.RequestId, identity.Generation, identity.Client);
                await Wire.SendAsync(control, await answer(request, reply, lifetime.Token), lifetime.Token);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
    }

    private static NamedPipeServerStream Server(string name) =>
        new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    public void Dispose()
    {
        lifetime.Cancel();
        control.Dispose();
        data.Dispose();
        serving.Wait(TimeSpan.FromSeconds(2));
        lifetime.Dispose();
    }
}
