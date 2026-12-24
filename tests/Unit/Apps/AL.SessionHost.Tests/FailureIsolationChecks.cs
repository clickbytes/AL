using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost;
using AL.SessionHost.Tests;

internal static class FailureIsolationChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await ConnectionAsync(limit.Token);
        await UnreachableAsync(limit.Token);
        await ReapAsync(all: false, limit.Token);
        await ReapAsync(all: true, limit.Token);
        Console.WriteLine("PASS an unexpected failure ends one connection or one session, not the host");
    }

    private static async Task ConnectionAsync(CancellationToken ct)
    {
        await using var host = new PipeHost();
        using var first = await host.ConnectAsync(ct);
        var failures = 1;
        // A type that no list of expected failures names.
        host.Accepted = () =>
        {
            if (Interlocked.Exchange(ref failures, 0) == 1) throw new NotSupportedException();
        };
        using (var failing = await host.OpenAsync(false, ct))
            Check(await failing.ReadAsync(new byte[1], ct) == 0, "the failing connection ends");
        Check((await first.CallAsync(first.New("list"), ct)).Sessions is { Length: 0 }, "the first client keeps working");
        using var next = await host.ConnectAsync(ct);
        Check((await next.CallAsync(next.New("list"), ct)).Error is null, "a new client is served");
        Check(!host.Workers.Any(worker => worker.IsCompleted), "no listener ended, so the host stays up");
    }

    // A host that nobody can reach must end, also while a client is connected.
    private static async Task UnreachableAsync(CancellationToken ct)
    {
        await using var host = new PipeHost();
        using var client = await host.ConnectAsync(ct);
        host.Exhausted = true;
        using var last = await host.OpenAsync(false, ct);
        var ended = await Task.WhenAny(host.Workers).WaitAsync(TimeSpan.FromSeconds(10), ct);
        Check(ended.IsFaulted, "the listener reports that it cannot listen");
    }

    private static async Task ReapAsync(bool all, CancellationToken ct)
    {
        var provider = new FakeProvider();
        var directory = new SessionDirectory(provider);
        var client = Guid.NewGuid();
        var generation = Guid.NewGuid();
        Task<Reply> Send(string op) => Request(new(op, Guid.NewGuid(), generation, client, Text: op == "create" ? "fake" : null,
            Columns: op == "create" ? 80 : 0, Rows: op == "create" ? 24 : 0));
        Task<Reply> Request(Request r) => directory.HandleAsync(r, new(r.RequestId, generation, client), false, ct);

        for (var i = 0; i < 2; i++) Check((await Send("create")).Error is null, "create");
        provider.Opened[0].FinishDisposal = () => Task.FromException(new InvalidOperationException("injected"));
        foreach (var terminal in provider.Opened) terminal.ProcessExited = true;
        await directory.ReapAsync(all);
        Check(directory.Empty && provider.Opened.All(t => t.Disposals == 1), "both sessions are removed");
        Check((await Send("domains")).RootReservedSlots == 0, "both reservations are released");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
