using AL.Terminal;
using static TerminalHelpers;

internal static class BlockedInputChecks
{
    internal static async Task RunAsync(CancellationToken ct)
    {
        var pipe = ConsoleInputPipe.Open();
        using var reader = pipe.Reader;
        await using var writer = pipe.Writer;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var write = writer.WriteAsync(new byte[1024 * 1024].AsMemory(), stop.Token).AsTask();
        await Task.Delay(100, ct);
        Check(!write.IsCompleted, "input pipe write must be pending without a consumer");
        stop.Cancel();
        try
        {
            await write.WaitAsync(CheckLimits.Hang, ct);
            throw new InvalidOperationException("Pending pipe write completed instead of cancelling.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            Check(write.IsCanceled && writer.IsConnected && reader.IsConnected,
                "cancelling the pending write keeps the isolated pipe open");
        }
        Console.WriteLine("PASS pending async input cancels without closing either endpoint");
    }
}
