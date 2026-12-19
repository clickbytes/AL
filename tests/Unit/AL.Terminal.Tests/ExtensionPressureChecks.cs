using System.Diagnostics;
using AL.Extensions;
using AL.Terminal;

internal static class ExtensionPressureChecks
{
    internal static async Task RunAsync(string fixture)
    {
        var image = Path.GetFullPath(fixture);
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = budget.Token;
        await using var worker = ExtensionWorkerProcess.Start(image, Path.GetDirectoryName(image)!,
            cpuBasisPoints: 200, memoryBytes: 64 * 1024 * 1024, processes: 1);

        var hello = new ExtensionMessage(ExtensionMessageKind.Hello, "fixture.worker", 1, 0, Guid.NewGuid());
        await ExtensionProtocol.WriteAsync(worker.Input, hello, cancellation: token);
        var ack = await ExtensionProtocol.ReadAsync(worker.Output, token);
        Check(ack.Message == hello with { Kind = ExtensionMessageKind.HelloAck }, "worker identity");

        var pause = hello with
        {
            Kind = ExtensionMessageKind.Invoke,
            InvocationId = Guid.NewGuid(),
            Operation = "fixture.pause-read@1"
        };
        await ExtensionProtocol.WriteAsync(worker.Input, pause, cancellation: token);
        var paused = await ExtensionProtocol.ReadAsync(worker.Output, token);
        Check(paused.Message.Kind == ExtensionMessageKind.Result &&
            paused.Message.InvocationId == pause.InvocationId && paused.Binary.AsSpan().SequenceEqual("paused"u8),
            "worker stopped reading");

        using var writeDeadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        var frame = pause with { InvocationId = Guid.NewGuid(), Operation = "fixture.echo@1" };
        var bytes = new byte[ExtensionProtocol.MaximumBinaryBytes];
        var write = ExtensionProtocol.WriteAsync(worker.Input, frame, bytes, writeDeadline.Token);
        await Task.Delay(150, token);
        Check(!write.IsCompleted && !worker.HasExited, "only the write is outstanding while worker is alive");
        var watch = Stopwatch.StartNew();
        writeDeadline.Cancel();
        try
        {
            await write.WaitAsync(TimeSpan.FromSeconds(2), token);
            throw new InvalidOperationException("The unread write unexpectedly completed.");
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            Check(!worker.HasExited, "write cancellation did not require process termination");
        }
        var cancelMs = watch.ElapsedMilliseconds;
        await worker.DisposeAsync();
        Check(worker.HasExited, "worker reaped");
        Console.WriteLine($"PASS blocked_write_bytes={bytes.Length} cancellation_ms={cancelMs} worker_reaped=true");
    }

    private static void Check(bool success, string checkpoint)
    {
        if (!success) throw new InvalidOperationException(checkpoint);
    }
}
