using AL.Contracts;
using AL.Runtime.Dispatch;
using Modules;

internal static class WavesDispatch
{
    internal static async Task Run(CancellationToken ct)
    {
        for (int series = 1; series <= 3; series++)
        {
            var handler = new WaveHandler();
            await using var client = new LocalClient<CountCells, int>(handler, 2);
            for (int wave = 1; wave <= 5; wave++)
            {
                var gate = new WaveGate();
                handler.Gate = gate;
                await RunBatch(client, gate, wave * 10, ct);
                var expected = new[] { wave * 10, wave * 10 + 2, wave * 10 + 5 };
                Require(handler.Calls.Count == 3 * wave &&
                        handler.Calls.TakeLast(3).SequenceEqual(expected),
                    $"handler execution ledger in series {series}, batch {wave}");
            }
            Console.WriteLine($"PASS local queue series={series} batches=5 completed=15 canceled=10 refused=5 outstanding=0");
        }
    }

    private static async Task RunBatch(LocalClient<CountCells, int> client, WaveGate gate,
        int first, CancellationToken ct)
    {
        var active = client.SendAsync(new(first, 2), ct);
        Task<int> survivor;
        using var queuedCancellation = new CancellationTokenSource();
        using var writerCancellation = new CancellationTokenSource();
        try
        {
            await gate.Entered.Task.WaitAsync(ct);
            var queued = client.SendAsync(new(first + 1, 2), queuedCancellation.Token);
            survivor = client.SendAsync(new(first + 2, 2), ct);
            var writer = client.SendWhenReadyAsync(new(first + 3, 2), 4, writerCancellation.Token);
            Require(client.Outstanding == 4 && !writer.IsCompleted, "bounded waiting writer");

            try
            {
                await client.SendWhenReadyAsync(new(first + 4, 2), 4, ct).WaitAsync(ct);
                throw new InvalidOperationException("Expected not_admitted");
            }
            catch (ModuleError error) when (error.Message == "not_admitted") { }

            writerCancellation.Cancel();
            await ExpectCanceled(writer.WaitAsync(ct), writerCancellation.Token);
            Require(client.Outstanding == 3, "waiting writer released its reservation");

            queuedCancellation.Cancel();
            await ExpectCanceled(queued.WaitAsync(ct), queuedCancellation.Token);
            Require(client.Outstanding == 3, "queued cancellation retained its slot until read");
        }
        finally
        {
            gate.Release.TrySetResult();
        }

        Require(await active.WaitAsync(ct) == first * 2, "active result");
        Require(await survivor.WaitAsync(ct) == (first + 2) * 2, "queued result");
        Require(client.Outstanding == 0, "queue drained");
        Require(await client.SendAsync(new(first + 5, 2), ct).WaitAsync(ct) == (first + 5) * 2,
            "result after drain");
        Require(client.Outstanding == 0, "fresh work drained");
    }

    private static async Task ExpectCanceled(Task<int> result, CancellationToken token)
    {
        try
        {
            await result;
            throw new InvalidOperationException("Expected cancellation");
        }
        catch (OperationCanceledException error) when (error.CancellationToken == token) { }
    }

    private static void Require(bool condition, string invariant)
    {
        if (!condition) throw new InvalidOperationException($"Local queue batch failed: {invariant}");
    }

    private sealed class WaveGate
    {
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class WaveHandler : IHandler<CountCells, int>
    {
        internal WaveGate Gate { get; set; } = new();
        internal List<int> Calls { get; } = [];

        public async Task<int> HandleAsync(CountCells request, CancellationToken ct)
        {
            Calls.Add(request.Columns);
            if (request.Columns % 10 == 0)
            {
                WaveGate gate = Gate;
                gate.Entered.TrySetResult();
                await gate.Release.Task.WaitAsync(ct);
            }
            return checked(request.Columns * request.Rows);
        }
    }
}
