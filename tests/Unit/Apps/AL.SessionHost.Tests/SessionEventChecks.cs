using System.Reflection;
using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost;
using AL.SessionHost.Tests;
using Modules;

internal sealed class SessionEventChecks
{
    private readonly Guid creator = Guid.NewGuid(), peer = Guid.NewGuid();
    private readonly SessionDirectory directory = new(new FakeProvider());
    private readonly CancellationToken ct;
    private SessionEventChecks(CancellationToken ct) => this.ct = ct;

    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        CheckRoutes();
        await HostAsync(limit.Token);
        await new SessionEventChecks(limit.Token).TransitionsAsync();
        await new SessionEventChecks(limit.Token).OverflowAsync();
        await new SessionEventChecks(limit.Token).FaultAsync();
        await new SessionEventChecks(limit.Token).FinalFaultAsync();
        await new SessionEventChecks(limit.Token).StuckAsync();
        Console.WriteLine("PASS 16 typed routes, ordered local events, last-drop rebuild, stale generation and subscriber failure");
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }

    private static async Task HostAsync(CancellationToken ct)
    {
        var provider = new FakeProvider();
        await using var modules = new SessionModuleHost(provider);
        await modules.StartAsync(ct);
        var sessions = modules.Directory;
        var activity = modules.Activity;
        var request = new Request("create", Guid.NewGuid(), sessions.Events.Generation, Guid.NewGuid())
            { Text = "fake", Columns = 80, Rows = 25 };
        var created = await sessions.HandleAsync(request, new(request.RequestId, request.Generation, request.Client), false, ct);
        Check(created.Info is not null, "Module start");
        while (activity.Capture().Length == 0) await Task.Delay(5, ct);
        await modules.DisposeAsync();
        await modules.DisposeAsync();
        Check(provider.Opened.Single().Disposals == 1 && sessions.Empty && activity.Capture().Length == 0,
            "The event receiver must outlive the last reaped session");
        await using var cancelled = new SessionModuleHost(provider);
        try { await cancelled.StartAsync(new CancellationToken(true)); }
        catch (OperationCanceledException) { return; }
        throw new InvalidOperationException("Cancelled module started");
    }

    private static void CheckRoutes()
    {
        var declarations = SessionControlRoute.Declarations();
        var expected = new (string Wire, bool RequiresSession, Type Request, Type Response)[]
        {
            ("list", false, typeof(ListSessions), typeof(SessionInfo[])),
            ("create", false, typeof(CreateShell), typeof(SessionInfo)),
            ("create.domain", false, typeof(CreateDomainShell), typeof(SessionInfo)),
            ("create.folder", false, typeof(CreateFolderShell), typeof(SessionInfo)),
            ("create.cli", false, typeof(CreateCliSession), typeof(SessionInfo)),
            ("create.ssh", false, typeof(CreateSshSession), typeof(SessionInfo)),
            ("create.extension", false, typeof(CreateProviderSession), typeof(SessionInfo)),
            ("create.agent", false, typeof(CreateAgentSession), typeof(SessionInfo)),
            ("create.agent.shell", false, typeof(CreateAgentShell), typeof(SessionInfo)),
            ("agent.sessions", false, typeof(ListSessionProfiles), typeof(SessionProfile[])),
            ("terminal.programs", false, typeof(ListSessionPrograms), typeof(SessionProgram[])),
            ("terminal.end", false, typeof(ReadSessionEnd), typeof(SessionEndAnswer)),
            ("terminal.idle", true, typeof(ReadSessionIdle), typeof(SessionIdle)),
            ("close.idle", true, typeof(EndIdleSession), typeof(SessionAcknowledgement)),
            ("attach", true, typeof(AttachSession), typeof(SessionInfo)),
            ("take", true, typeof(TakeSession), typeof(SessionInfo)),
            ("claim", true, typeof(ClaimSession), typeof(SessionInfo)),
            ("detach", true, typeof(DetachSession), typeof(SessionAcknowledgement)),
            ("close", true, typeof(CloseSession), typeof(SessionAcknowledgement)),
            ("resources", true, typeof(ReadSessionResources), typeof(TerminalResourceSnapshot)),
            ("resources.limits", true, typeof(SetSessionLimits), typeof(TerminalResourceSnapshot)),
            ("terminal.prompts", true, typeof(ReadSessionPrompts), typeof(TerminalPrompts)),
            ("domains", false, typeof(ListAdmissionDomains), typeof(TerminalDomainsSnapshot)),
            ("domains.limit", true, typeof(SetDomainSlotLimit), typeof(TerminalDomainsSnapshot))
        };
        void CheckContracts(SessionRoutes.Route[] routes)
        {
            Check(routes.Length == expected.Length, "Incomplete route list");
            foreach (var route in routes)
            {
                var contract = expected.SingleOrDefault(item => item.Wire == route.Wire);
                Check(contract.Request == route.Contract && contract.Response == route.Response &&
                    contract.RequiresSession == route.RequiresSession,
                    $"Wrong route contract or session requirement for {route.Wire}");
            }
        }
        CheckContracts(declarations);
        var changed = declarations.ToArray();
        changed[0] = changed[0] with { RequiresSession = true };
        var mutationRejected = false;
        try { CheckContracts(changed); }
        catch (InvalidOperationException) { mutationRejected = true; }
        Check(mutationRejected, "Session requirement mutation was accepted");
        foreach (var route in declarations)
            Check(route.Contract.GetCustomAttribute<OperationAttribute>()?.Key == $"{route.Id}@1",
                $"Wrong operation metadata for {route.Wire}");
        void Invalid(params SessionRoutes.Route[] invalid)
        {
            try { _ = new SessionRoutes(invalid); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("Bad session composition accepted");
        }
        Invalid(declarations[..^1]);
        Invalid([.. declarations[..^1], declarations[0]]);
        Invalid([.. declarations[..^1], declarations[^1] with { Invoke = null! }]);
        Invalid([.. declarations[..^1], declarations[^1] with { Id = declarations[0].Id }]);
    }

    private async Task<Reply> Send(string op, Guid client, Guid id = default, long epoch = 0, string? value = null,
        TerminalJobLimits? limits = null)
    {
        var request = new Request(op, Guid.NewGuid(), directory.Events.Generation, client, id, epoch) with
        { Text = value, Limits = limits };
        if (op == "create") request = request with { Text = "fake", Columns = 80, Rows = 25 };
        var reply = await directory.HandleAsync(request, new(request.RequestId, request.Generation, client), false, ct);
        if (reply.Error is not null) throw new InvalidOperationException(reply.Error);
        return reply;
    }

    private async Task WaitAsync(Func<bool> ready)
    {
        while (!ready()) await Task.Delay(5, ct);
    }

    private async Task TransitionsAsync()
    {
        var listener = new Listener();
        await using var dispatcher = new SessionEventDispatcher(directory.Events, listener);
        dispatcher.Start();
        var id = (await Send("create", creator)).Info!.Id;
        await Send("attach", peer, id);
        await Send("attach", peer, id);
        await Send("take", peer, id, 1);
        await Send("resources.limits", peer, id, 2, limits: new(200, null, null));
        await Send("resources.limits", peer, id, 2, limits: new(200, null, null));
        await directory.DisconnectAsync(peer);
        await directory.DisconnectAsync(peer);
        await Send("claim", creator, id, 3);
        var snapshot = directory.Events.Snapshot();
        await WaitAsync(() => dispatcher.Position == snapshot.Position);
        Check(listener.View.Capture().SequenceEqual(snapshot.Sessions), "Subscriber drift");
        await listener.View.OnAsync(listener.Seen.Last(), ct);
        await listener.View.OnAsync(new SessionCreated(new(Guid.NewGuid(), Guid.NewGuid(), 1, 1)), ct);
        Check(listener.View.Capture().SequenceEqual(snapshot.Sessions), "Duplicate or stale event");
        await Send("close", creator, id, 4);
        await directory.ReapAsync(true);
        await WaitAsync(() => dispatcher.Position == directory.Events.Snapshot().Position);
        Check(listener.Seen.ToArray() is [SessionCreated, SessionAttached, WriterChanged { Occupied: true },
            LimitsChanged { Limits: { CpuBasisPoints: 200, MemoryBytes: null } }, WriterChanged { Occupied: false }, SessionDetached,
            WriterChanged { Occupied: true }, SessionEnded { Reason: SessionEndReason.Closed, CleanupFailed: false }],
            "Incorrect lifecycle");
        Check(listener.Seen.Select(e => e.Stamp.Sequence).SequenceEqual(Enumerable.Range(1, 8).Select(i => (long)i)),
            "Non-contiguous lifecycle");
    }

    private async Task OverflowAsync()
    {
        var listener = new Listener { Block = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var dispatcher = new SessionEventDispatcher(directory.Events, listener, 1);
        dispatcher.Start();
        var id = (await Send("create", creator)).Info!.Id;
        await listener.Entered.Task.WaitAsync(ct);
        await Send("attach", peer, id);
        await Send("close", creator, id, 1);
        Check(dispatcher.Dropped == 1, "Final event was not dropped");
        listener.Block.SetResult();
        await WaitAsync(() => dispatcher.Position == 3);
        Check(listener.View.Capture().Length == 0, "Missing final snapshot");
    }

    private async Task FaultAsync()
    {
        var listener = new Listener { Fail = true };
        await using var dispatcher = new SessionEventDispatcher(directory.Events, listener);
        dispatcher.Start();
        await Send("create", creator);
        await WaitAsync(() => dispatcher.Position == 1);
        Check(dispatcher.Failures == 1 && listener.View.Capture().Length == 1, "Subscriber fault recovery");
        await directory.ReapAsync(true);
        await WaitAsync(() => dispatcher.Position == 2);
        Check(listener.Seen.Last() is SessionEnded { Reason: SessionEndReason.Shutdown }, "Shutdown");
    }

    private async Task FinalFaultAsync()
    {
        var listener = new Listener();
        var dispatcher = new SessionEventDispatcher(directory.Events, listener);
        dispatcher.Start();
        await Send("create", creator);
        await WaitAsync(() => dispatcher.Position == 1);
        listener.Block = new(TaskCreationOptions.RunContinuationsAsynchronously);
        listener.Fail = true;
        listener.Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await directory.ReapAsync(true);
        await listener.Entered.Task.WaitAsync(ct);
        var draining = dispatcher.DisposeAsync().AsTask();
        listener.Block.SetResult();
        await draining.WaitAsync(ct);
        Check(dispatcher.Failures == 1 && listener.View.Capture().Length == 0, "Lost final recovery");
    }

    private async Task StuckAsync()
    {
        var listener = new Listener { Block = new(TaskCreationOptions.RunContinuationsAsynchronously), StallCancellation = true };
        var dispatcher = new SessionEventDispatcher(directory.Events, listener);
        dispatcher.Start();
        await Send("create", creator);
        await listener.Entered.Task.WaitAsync(ct);
        try
        {
            await dispatcher.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3), ct);
        }
        finally
        {
            listener.Block.SetResult();
            await directory.ReapAsync(true);
        }
    }

    private sealed class Listener : ISessionSubscriber
    {
        internal readonly SessionActivity View = new();
        internal readonly List<SessionEvent> Seen = [];
        internal TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool StallCancellation;
        internal TaskCompletionSource? Block;
        internal bool Fail;
        public Task ReplaceAsync(SessionEventSnapshot snapshot, CancellationToken ct) => View.ReplaceAsync(snapshot, ct);
        public async Task OnAsync(SessionEvent message, CancellationToken ct)
        {
            Seen.Add(message);
            using var registration = StallCancellation ? ct.Register(() => Block!.Task.GetAwaiter().GetResult()) : default;
            Entered.TrySetResult();
            if (Block is not null) await Block.Task.WaitAsync(ct);
            if (Fail)
            {
                Fail = false;
                throw new IOException("injected subscriber failure");
            }
            await View.OnAsync(message, ct);
        }
    }
}
