using AL.Session.Contracts;
using AL.SessionHost;
using AL.SessionHost.Tests;
using AL.Session.Transport;

internal static class ExtensionPlacementChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = limit.Token;
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var generation = Guid.NewGuid();
        var retired = new List<Guid>();
        var retirement = Signal();
        var allowRetirement = Signal();
        var terminal = new FakeTerminal(1);
        var session = new OwnedSession(terminal, "fake", first, async id =>
        {
            retired.Add(id);
            if (retired.Count == 1)
            {
                retirement.SetResult();
                await allowRetirement.Task.WaitAsync(token);
            }
        });
        var unrelated = new OwnedSession(new FakeTerminal(2), "fake", first, _ => Task.CompletedTask);
        Request New(string op, Guid client, long epoch = 0, Guid? id = null) =>
            new(op, Guid.NewGuid(), generation, client, id ?? session.Id, epoch);
        Reply ReplyFor(Request request) => new(request.RequestId, request.Generation, request.Client);
        Task<Reply> Execute(Request request) => SessionControlRoute.Dispatch(request, ReplyFor(request), session, token)
            ?? throw new InvalidOperationException("Expected a typed session control operation.");
        Task<Reply> Extension(Request request, Func<Task<Reply>> apply) =>
            session.WithWriterAsync(request, ReplyFor(request), token, apply);
        var observer = New("extensions.call", second, 1);
        static Task<Reply> Unexpected() => throw new InvalidOperationException("Unauthorized worker effect.");
        Check((await Extension(observer, Unexpected)).Error == "not_attached", "unattached client cannot run a worker");
        await Execute(New("attach", second));
        Check((await Extension(observer, Unexpected)).Error == "observer", "observer cannot run a worker");

        var entered = Signal();
        var finish = Signal();
        var invocation = New("extensions.call", first, 1);
        var inFlight = Extension(invocation, async () =>
        {
            entered.SetResult();
            await finish.Task.WaitAsync(token);
            return ReplyFor(invocation);
        });
        await entered.Task.WaitAsync(token);
        var take = Execute(New("take", second, 1));
        Check(!take.IsCompleted, "take cannot pass an outstanding writer effect");
        var parallel = New("extensions.call", first, 1, unrelated.Id);
        Check((await unrelated.WithWriterAsync(parallel, ReplyFor(parallel), token,
            () => Task.FromResult(ReplyFor(parallel)))).Error is null, "unrelated session stays available");
        finish.SetResult();
        Check((await inFlight).Error is null, "previous writer effect completed before take");
        await retirement.Task.WaitAsync(token);
        var next = New("extensions.call", second, 2);
        var newEffect = Extension(next, () => Task.FromResult(ReplyFor(next)));
        Check(!take.IsCompleted && !newEffect.IsCompleted, "take and new writer wait for scoped retirement");
        allowRetirement.SetResult();
        Check((await take).Info?.Epoch == 2 && (await newEffect).Error is null &&
            retired.SequenceEqual([session.Id]), "new writer takes only after scoped cleanup");
        Check((await Extension(invocation, Unexpected)).Error == "stale_epoch", "old lease is rejected");

        await Execute(New("detach", first));
        Check(retired.Count == 1, "observer detach leaves writer extension alone");
        await session.DisconnectAsync(second);
        Check(retired.SequenceEqual([session.Id, session.Id]), "writer disconnect retires the session scope");
        await session.EndAsync();
        Check(terminal.Disposals == 1 && retired.Count == 3, "reaping closes terminal and retires its scope");

        var call = invocation with { Extension = new ExtensionControl(Generation: Guid.NewGuid(), CapabilityId: "fixture.status", Payload: []) };
        Check(CommandPolicy.Check(call, false) is null && CommandPolicy.Check(call with { Session = Guid.Empty, Epoch = 0 }, false) is null,
            "shared and per-session shapes accepted");
        Check(CommandPolicy.Check(call with { Epoch = 0 }, false) == "invalid_extension_request" &&
            CommandPolicy.Check(call with { Session = Guid.Empty }, false) == "invalid_extension_request" &&
            CommandPolicy.Check(call with { Op = "extensions.capabilities", Extension = null }, false) == "invalid_extension_request",
            "scope/epoch pairs and capability query are enforced");
        Console.WriteLine("PASS per-session placement authorization, serialized takeover and scoped retirement");
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static void Check(bool success, string checkpoint)
    {
        if (!success) throw new InvalidOperationException(checkpoint);
    }
}
