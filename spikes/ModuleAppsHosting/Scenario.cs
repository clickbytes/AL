using System.Diagnostics;
using AL.Session.Contracts;
using Modules;

namespace HostingSpike;

[Operation("al.session.writer.changed", 1, "Lease changed in the hosting fixture.")]
public sealed record ChangeNotice(WriterChanged Change) : IEvent;

// One deterministic, in-memory lease. No terminal process, IPC connection or auth bypass.
internal sealed class Fixture
{
    internal Guid Generation { get; } = Guid.NewGuid();
    internal SessionInfo Session = new(Guid.NewGuid(), "pwsh", 1, 1, 1, false, false);
    internal List<WriterChanged> Changes { get; } = [];
    internal TaskCompletionSource? Pause;
    internal int Disposals;
}

internal sealed class Gateway(Fixture state, IClient<ListSessions, SessionInfo[]> list,
    IClient<ClaimSession, SessionInfo> claim) : IDisposable
{
    public IClient<ListSessions, SessionInfo[]> List => list;
    public IClient<ClaimSession, SessionInfo> Claim => claim;
    public void Dispose() => state.Disposals++;
}

internal sealed class Handlers(Fixture state, IPublisher<ChangeNotice> publisher) :
    IHandler<ListSessions, SessionInfo[]>, IHandler<ClaimSession, SessionInfo>
{
    public async Task<SessionInfo[]> HandleAsync(ListSessions query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (state.Pause is { } paused)
        {
            paused.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
        }
        return [state.Session];
    }

    public async Task<SessionInfo> HandleAsync(ClaimSession request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var session = state.Session;
        if (session.Id != request.SessionId || request.Epoch != session.Epoch)
            throw new ModuleError("stale_epoch");
        if (session.CanWrite) throw new ModuleError("busy");
        state.Session = session with { Epoch = session.Epoch + 1, CanWrite = true };
        var stamp = new SessionStamp(state.Generation, session.Id, 1, state.Session.Epoch);
        await publisher.PublishAsync(new ChangeNotice(new WriterChanged(stamp, true)), ct);
        return state.Session;
    }
}

internal sealed class Observer(Fixture state) : ISubscriber<ChangeNotice>
{
    public Task OnAsync(ChangeNotice message, CancellationToken ct)
    {
        state.Changes.Add(message.Change);
        return Task.CompletedTask;
    }
}

internal sealed class Scenario
{
    private string phase = "start";
    private readonly Fixture state = new();
    private readonly Stopwatch clock = new();

    public static async Task<int> Main()
    {
        var scenario = new Scenario();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            scenario.clock.Start();
            await Bootstrap.RunAsync(scenario.state, scenario.ExecuteAsync, limit.Token);
            Check(scenario.state.Disposals == 1, "gateway was not disposed exactly once");
            Console.WriteLine("SPIKE ok=1");
            return 0;
        }
        catch (Exception ex)
        {
            var root = ex.GetBaseException();
            Console.Error.WriteLine($"SPIKE failed={scenario.phase} type={root.GetType().Name} reason={root.Message}");
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private async Task ExecuteAsync(Gateway gateway, CancellationToken ct)
    {
        Console.WriteLine($"SPIKE ready_us={clock.Elapsed.Ticks / 10}");
        var initial = state.Session;
        phase = "list";
        var first = await gateway.List.SendAsync(new(), ct);
        Check(first is [var item] && item == initial, "initial list");
        Console.WriteLine($"SPIKE first_us={clock.Elapsed.Ticks / 10}");
        phase = "claim";
        var request = new ClaimSession(initial.Id, initial.Epoch);
        var claimed = await gateway.Claim.SendAsync(request, ct);
        Check(claimed == (initial with { CanWrite = true, Epoch = initial.Epoch + 1 }), "claim");
        phase = "event";
        var expected = new WriterChanged(new SessionStamp(state.Generation, initial.Id, 1, claimed.Epoch), true);
        Check(state.Changes is [var change] && change == expected, "writer event");
        phase = "stale";
        try
        {
            await gateway.Claim.SendAsync(request, ct);
            throw new InvalidOperationException("stale claim succeeded");
        }
        catch (ModuleError error) when (error.Message == "stale_epoch") { }

        phase = "cancel";
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        state.Pause = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = gateway.List.SendAsync(new(), cancel.Token);
        if (await Task.WhenAny(state.Pause.Task, pending).WaitAsync(ct) == pending)
        {
            await pending;
            throw new InvalidOperationException("list did not block");
        }
        cancel.Cancel();
        try
        {
            await pending.WaitAsync(ct);
            throw new InvalidOperationException("blocked list completed");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        state.Pause = null;
        phase = "recheck";
        var current = await gateway.List.SendAsync(new(), ct);
        Check(current is [var session] && session == claimed && state.Changes.Count == 1, "state after rejection/cancellation");
        using var process = Process.GetCurrentProcess();
        Console.WriteLine($"SPIKE private={process.PrivateMemorySize64} rss={process.WorkingSet64}");
        phase = "stop";
    }

    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }
}
