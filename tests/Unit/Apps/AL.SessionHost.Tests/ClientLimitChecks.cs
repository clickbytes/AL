using System.Diagnostics;
using System.IO.Pipes;
using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost;
using AL.SessionHost.Tests;

internal static class ClientLimitChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await ManyClientsAsync(limit.Token);
        Console.WriteLine("PASS 20 clients at once, 64 in total, host_busy for the next and a place freed on leaving");
        await SilentClientsAsync(limit.Token);
        Console.WriteLine("PASS silent connections are dropped after five seconds and block nobody");
        await StopAsync(limit.Token);
        Console.WriteLine("PASS an open connection keeps the host alive and a stop waits for it");
    }

    private static async Task ManyClientsAsync(CancellationToken ct)
    {
        await using var host = new PipeHost();
        var clients = new List<PipeClient>();
        try
        {
            using (var soon = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                soon.CancelAfter(TimeSpan.FromSeconds(15));
                clients.AddRange(await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => host.ConnectAsync(soon.Token))));
                var replies = await Task.WhenAll(clients.Select(c => c.CallAsync(c.New("list"), soon.Token)));
                Check(replies.All(r => r.Error is null), "20 clients work at the same time");
            }
            while (clients.Count < 64) clients.Add(await host.ConnectAsync(ct));

            var watch = Stopwatch.StartNew();
            using (var extra = await host.OpenAsync(false, ct))
            {
                var hello = PipeClient.Hello();
                var busy = await PipeClient.ExchangeAsync(extra, hello, ct);
                // Well before the five seconds after which a silent connection ends.
                Check(watch.Elapsed < TimeSpan.FromSeconds(4), $"busy reply after {watch.Elapsed}");
                Check(busy.Error == SessionErrorCodes.HostBusy && busy.RequestId == hello.RequestId &&
                    busy.Version == 1 && busy.Generation != default && busy.Client != default,
                    "the client accepts the busy reply");
                Check(await extra.ReadAsync(new byte[1], ct) == 0, "the refused connection is closed");
            }

            clients[0].Dispose();
            clients.RemoveAt(0);
            while (true)
            {
                try
                {
                    clients.Add(await host.ConnectAsync(ct));
                    break;
                }
                catch (InvalidOperationException refused) when (refused.Message == SessionErrorCodes.HostBusy)
                {
                    await Task.Delay(20, ct);
                }
            }
            Check((await clients[^1].CallAsync(clients[^1].New("list"), ct)).Error is null, "the freed place serves");
        }
        finally
        {
            foreach (var client in clients) client.Dispose();
        }
    }

    private static async Task SilentClientsAsync(CancellationToken ct)
    {
        await using var host = new PipeHost();
        var silent = new List<NamedPipeClientStream>();
        try
        {
            var watch = Stopwatch.StartNew();
            for (var i = 0; i < 40; i++) silent.Add(await host.OpenAsync(i % 2 == 0, ct));
            using var client = await host.ConnectAsync(ct);
            Check((await client.CallAsync(client.New("list"), ct)).Error is null, "a client is served beside the silent ones");
            var ends = await Task.WhenAll(silent.Select(pipe => pipe.ReadAsync(new byte[1], ct).AsTask()))
                .WaitAsync(TimeSpan.FromSeconds(20), ct);
            Check(ends.All(read => read == 0) && watch.Elapsed >= TimeSpan.FromSeconds(4.5),
                $"silent connections end after five seconds, not {watch.Elapsed}");
        }
        finally
        {
            foreach (var pipe in silent) pipe.Dispose();
        }
    }

    private static async Task StopAsync(CancellationToken ct)
    {
        await using var host = new PipeHost();
        using var client = await host.ConnectAsync(ct);
        var session = (await client.CallAsync(client.New("create") with { Text = "fake", Columns = 80, Rows = 24 }, ct)).Info!;
        await host.Directory.ReapAsync();
        Check(!host.Lifetime.TryExpire(), "a served client keeps the host");

        using var release = new ManualResetEventSlim();
        var accepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Accepted = () =>
        {
            accepted.TrySetResult();
            release.Wait(TimeSpan.FromSeconds(20));
        };
        using var late = await host.OpenAsync(false, ct);
        await accepted.Task.WaitAsync(ct);
        var stopped = host.StopAsync();
        await Task.WhenAny(stopped, Task.Delay(TimeSpan.FromMilliseconds(300), ct));
        Check(!stopped.IsCompleted, "a stop waits for an open connection");
        release.Set();
        await stopped.WaitAsync(TimeSpan.FromSeconds(20), ct);
        Check(!host.Directory.ActiveSessions.Single().Describe(client.Id).CanWrite && session.CanWrite,
            "the stop disconnected the client before it ended");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
