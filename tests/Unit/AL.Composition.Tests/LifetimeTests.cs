using AL.Runtime.Composition;

namespace AL.Composition.Tests;

internal static class LifetimeTests
{
    public static async Task SingleUse()
    {
        var trace = new Trace();
        var host = new ModuleHost(trace.Register("a"));
        await host.StartAsync(default);
        await Check.ThrowsAsync<InvalidOperationException>(() => host.StartAsync(default));
        await host.DisposeAsync();
        await host.DisposeAsync();
        await Check.ThrowsAsync<InvalidOperationException>(() => host.StartAsync(default));
        var unused = new ModuleHost(trace.Register("b"));
        await unused.DisposeAsync();
        await Check.ThrowsAsync<InvalidOperationException>(() => unused.StartAsync(default));
        trace.Expect("create a", "start a", "stop a");
        Console.WriteLine("PASS single use and repeated disposal");
    }

    public static async Task FactoryFailure()
    {
        foreach (var mode in new[] { "throw", "null", "reuse" })
        {
            var trace = new Trace();
            var a = trace.Register("a");
            IModuleLifetime? first = null;
            var host = new ModuleHost(
                a with { Create = () => first = a.Create() },
                trace.Register("b") with
                {
                    Create = () => mode switch
                    {
                        "throw" => throw new InvalidOperationException("factory"),
                        "null" => null!,
                        _ => first!
                    }
                });
            await Check.ThrowsAsync<InvalidOperationException>(() => host.StartAsync(default));
            await host.DisposeAsync();
            trace.Expect("create a", "start a", "stop a");
            Console.WriteLine("PASS factory " + mode);
        }
    }

    public static async Task PartialStartAndRollbackFailure()
    {
        var trace = new Trace();
        var startup = new Exception("startup");
        var rollback = new Exception("rollback");
        var host = new ModuleHost(trace.Register("a"),
            trace.Register("b", async _ => { await Task.Yield(); throw startup; }, () => throw rollback),
            trace.Register("c"));
        var error = await Check.ThrowsAsync<AggregateException>(() => host.StartAsync(default));
        Check.That(error.InnerExceptions.SequenceEqual([startup, rollback]), "Lost startup or rollback error.");
        Check.That(host.Status().Length == 0, "Exposed partial startup.");
        await Check.ThrowsAsync<InvalidOperationException>(() => host.StartAsync(default));
        await host.DisposeAsync();
        trace.Expect("create a", "start a", "create b", "start b", "stop b", "stop a");
        Console.WriteLine("PASS partial startup and rollback failures");
    }

    public static async Task CancellationBeforeStart()
    {
        var trace = new Trace();
        await using var host = new ModuleHost(trace.Register("a"));
        await Check.ThrowsAsync<OperationCanceledException>(() => host.StartAsync(new CancellationToken(true)));
        trace.Expect();
        Console.WriteLine("PASS cancellation before creation");
    }

    public static async Task CancellationDuringCreation()
    {
        using var source = new CancellationTokenSource();
        var trace = new Trace();
        var a = trace.Register("a");
        var host = new ModuleHost(a with
        {
            Create = () =>
            {
                var instance = a.Create();
                source.Cancel();
                return instance;
            }
        });
        await Check.ThrowsAsync<OperationCanceledException>(() => host.StartAsync(source.Token));
        await host.DisposeAsync();
        trace.Expect("create a", "stop a");
        Console.WriteLine("PASS cancellation inside factory");
    }

    public static async Task CancellationDuringStart()
    {
        using var source = new CancellationTokenSource();
        var trace = new Trace();
        var host = new ModuleHost(trace.Register("a"), trace.Register("b", ct =>
        {
            Check.That(ct == source.Token, "Start token lost.");
            source.Cancel();
            return ValueTask.CompletedTask;
        }));
        var error = await Check.ThrowsAsync<OperationCanceledException>(() => host.StartAsync(source.Token));
        Check.That(error.CancellationToken == source.Token, "Wrong cancellation token.");
        await host.DisposeAsync();
        trace.Expect("create a", "start a", "create b", "start b", "stop b", "stop a");
        Console.WriteLine("PASS cancellation during final start");
    }

    public static async Task StopFailures()
    {
        var trace = new Trace();
        var first = new Exception("first");
        var second = new Exception("second");
        var host = new ModuleHost(trace.Register("a"),
            trace.Register("b", stop: () => throw second),
            trace.Register("c", stop: () => ValueTask.FromException(first)));
        await host.StartAsync(default);
        var error = await Check.ThrowsAsync<AggregateException>(() => host.DisposeAsync().AsTask());
        Check.That(error.InnerExceptions.SequenceEqual([first, second]), "Lost stop error.");
        await host.DisposeAsync();
        trace.Expect("create a", "start a", "create b", "start b", "create c", "start c",
            "stop c", "stop b", "stop a");
        Console.WriteLine("PASS all stops attempted, failures preserved");
    }

    public static async Task ConcurrentTransitions()
    {
        var trace = new Trace();
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var host = new ModuleHost(trace.Register("a", _ => new ValueTask(ready.Task), () =>
        {
            stopping.SetResult();
            return new ValueTask(done.Task);
        }));
        var start = host.StartAsync(default);
        await Check.ThrowsAsync<InvalidOperationException>(() => host.StartAsync(default));
        var dispose = host.DisposeAsync().AsTask();
        Check.That(!dispose.IsCompleted && host.Status().Length == 0, "Dispose or exposure during start.");
        trace.Expect("create a", "start a");
        ready.SetResult();
        await start;
        await stopping.Task;
        await Check.ThrowsAsync<InvalidOperationException>(() => host.StartAsync(default));
        var again = host.DisposeAsync().AsTask();
        Check.That(!again.IsCompleted && host.Status().Length == 0, "Dispose or exposure during stop.");
        done.SetResult();
        await Task.WhenAll(dispose, again);
        trace.Expect("create a", "start a", "stop a");
        Console.WriteLine("PASS serialized lifecycle transitions");
    }
}
