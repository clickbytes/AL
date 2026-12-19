using AL.Desktop;

internal static class ResourceSampleChecks
{
    internal static async Task RunAsync()
    {
        var received = new List<ResourceViewState>();
        var samples = new ResourceSampleCoordinator(received.Add);
        var key = new ResourceTarget(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 5, false, null, 2);
        var a = new ResourceViewState(key, null, "A", null, null, null, true);
        var b = a with { Target = key with { Session = Guid.NewGuid() }, Shell = "B" };
        var first = new TaskCompletionSource<ResourceViewState>(TaskCreationOptions.RunContinuationsAsynchronously);
        var readA = samples.SelectAsync(a, _ => first.Task);
        await samples.SelectAsync(b, _ => Task.FromResult(b));
        first.SetResult(a);
        await readA;
        if (received.Count != 3 || received[^1] != b with { Busy = false })
            throw new InvalidOperationException("Late A replaced the result for B.");

        var delayed = new TaskCompletionSource<ResourceViewState>(TaskCreationOptions.RunContinuationsAsynchronously);
        var beforeWrite = samples.SelectAsync(b, _ => delayed.Task, force: true);
        var changed = b with { Message = "confirmed" };
        await samples.SelectAsync(b, _ => Task.FromResult(changed), force: true);
        delayed.SetResult(b);
        await beforeWrite;
        if (received[^1].Message != "confirmed") throw new InvalidOperationException("A read before a write won the race.");

        var ended = b with { Target = b.Target with { Exited = true } };
        await samples.SelectAsync(ended, _ => Task.FromResult(ended));
        if (!received[^1].Target.Exited) throw new InvalidOperationException("Observer exit was ignored.");
        var closed = new TaskCompletionSource<ResourceViewState>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = samples.SelectAsync(a, _ => closed.Task);
        samples.Clear();
        var count = received.Count;
        closed.SetResult(a);
        await pending;
        if (received.Count != count) throw new InvalidOperationException("Closed inspector accepted a late result.");
        var lease = new SessionTarget(key.Session, key.Epoch, 12);
        foreach (var other in new SessionTarget?[] { null, lease with { Activation = 13 }, lease with { Epoch = 6 } })
        {
            try { SessionCpuLimit.RequireWriter(lease, other); }
            catch (InvalidOperationException) { continue; }
            throw new InvalidOperationException("Accepted a stale CPU write.");
        }
        Console.WriteLine("PASS delayed resource replies, refresh after write, observer exit, close and writer activation");
    }
}
