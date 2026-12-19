using AL.Runtime.Authorization;
using AL.Runtime.Dispatch;
using Modules;

internal static class AuthorizationChecks
{
    private static readonly AuthenticatedPeer Peer = new(7, 100);
    private const BrokerPermission Status = BrokerPermission.Status;
    private const BrokerPermission Measure = BrokerPermission.Measure;

    internal static async Task Run(CancellationToken ct)
    {
        TestGrantLifetime();
        TestOwnerRestriction();
        await TestRevocationWhileQueued(ct, false);
        await TestRevocationWhileQueued(ct, true);
        Console.WriteLine("PASS authorization generation, queued revocation, reconnect and explicit regrant");
    }

    private static void TestGrantLifetime()
    {
        var generation = Guid.NewGuid();
        var policy = new BrokerAuthorization(generation, capacity: 1);
        var next = Peer with { StartTimeUtcTicks = 200 };
        Reject(() => policy.Capture(Peer, Status, null));
        policy.Bootstrap(Peer, Status | Measure);
        var lease = policy.Capture(Peer, Measure, generation);
        Reject(() => policy.Capture(Peer, Status, Guid.NewGuid()), "stale_generation");
        Reject(() => new BrokerAuthorization(generation).Execute(lease, () => 1), "stale_generation");
        Reject(() => policy.Capture(next, Measure, null));
        Reject(() => policy.Bootstrap(next, Status));

        policy.Revoke(Peer);
        policy.Bootstrap(Peer, Status | Measure);
        Reject(() => policy.Capture(Peer, Status, null));
        Reject(() => policy.Capture(Peer, Measure, null));
        policy.Grant(Peer, Measure);
        Reject(() => policy.Capture(Peer, Status, null));
        Reject(() => policy.Execute(lease, () => 1));
        Require(policy.Execute(policy.Capture(Peer, Measure, generation), () => 17) == 17);

        policy.ForgetExited(Peer);
        policy.Bootstrap(next, Status);
        Reject(() => policy.Execute(lease, () => 1));
        Require(policy.Execute(policy.Capture(next, Status, null), () => 23) == 23);
    }

    private static void TestOwnerRestriction()
    {
        var policy = new BrokerAuthorization(Guid.NewGuid());
        policy.Bootstrap(Peer, Status);
        var lease = policy.Capture(Peer, Status, null);
        policy.Restrict(Measure);
        Reject(() => policy.Capture(Peer, Status, null));
        Reject(() => policy.Capture(Peer, Measure, null));
        policy.Restrict(Status | Measure);
        Reject(() => policy.Execute(lease, () => 1));
        Reject(() => policy.Capture(Peer, Measure, null));
        Require(policy.Execute(policy.Capture(Peer, Status, null), () => 2) == 2);
    }

    private static async Task TestRevocationWhileQueued(CancellationToken ct, bool global)
    {
        var policy = new BrokerAuthorization(Guid.NewGuid());
        policy.Bootstrap(Peer, Measure);
        var handler = new GatedHandler(policy);
        await using var queue = new LocalClient<Work, int>(handler, 2);
        var lease = policy.Capture(Peer, Measure, null);
        var running = queue.SendAsync(new(lease, 1), ct);
        Task<int> pending;
        try
        {
            await handler.Entered.Task.WaitAsync(ct);
            pending = queue.SendAsync(new(lease, 2), ct);
            if (global)
            {
                policy.Restrict(Status);
                policy.Restrict(Status | Measure);
            }
            else policy.Revoke(Peer);
        }
        finally
        {
            handler.Release.TrySetResult();
        }

        Require(await running == 1);
        try
        {
            await pending;
            throw new InvalidOperationException("Queued work escaped revocation.");
        }
        catch (ModuleError error) when (error.Message == "access_denied")
        {
            Require(handler.Effects.SequenceEqual([1]));
        }

        policy.Grant(Peer, Measure);
        Require(await queue.SendAsync(new(policy.Capture(Peer, Measure, null), 3), ct) == 3);
        Require(handler.Effects.SequenceEqual([1, 3]));
    }

    private static void Reject(Action operation, string code = "access_denied")
    {
        try { operation(); }
        catch (ModuleError error) when (error.Message == code) { return; }
        throw new InvalidOperationException($"Expected {code}.");
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException("Authorization test invariant failed.");
    }

    private sealed record Work(AuthorizationLease Lease, int Value) : IQuery<int>;

    private sealed class GatedHandler(BrokerAuthorization policy) : IHandler<Work, int>
    {
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal List<int> Effects { get; } = new();

        public Task<int> HandleAsync(Work work, CancellationToken ct) =>
            policy.Execute(work.Lease, () => ApplyAsync(work.Value, ct));

        private async Task<int> ApplyAsync(int value, CancellationToken ct)
        {
            if (value == 1)
            {
                Entered.TrySetResult();
                await Release.Task.WaitAsync(ct);
            }
            Effects.Add(value);
            return value;
        }
    }
}
