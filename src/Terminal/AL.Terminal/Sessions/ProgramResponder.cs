namespace AL.Terminal;

/// <summary>
/// Sends the answers of the terminal to the programs, one at a time and in order. Adding never waits, because the
/// thread that adds also reads the output, and a program that reads nothing must still be able to write.
/// </summary>
internal sealed class ProgramResponder(Func<byte[], CancellationToken, Task> send, CancellationToken stop)
{
    internal const int PendingLimit = 4096;
    private readonly Queue<byte[]> pending = new();
    private readonly TaskCompletionSource open = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int pendingBytes;
    private bool sending;
    private Task sender = Task.CompletedTask;

    /// <summary>Ends when nothing is being sent. It never fails.</summary>
    internal Task Completion
    {
        get { lock (pending) return sender; }
    }

    // Output can arrive before the process that takes the input exists.
    internal void Open() => open.TrySetResult();

    internal void Add(byte[] answer)
    {
        // A title report repeats text that any output chose, and would type it into the program.
        if (answer is [0x1b, (byte)']', (byte)'l' or (byte)'L', ..]) return;
        lock (pending)
        {
            if (stop.IsCancellationRequested || pendingBytes + answer.Length > PendingLimit) return;
            pending.Enqueue(answer);
            pendingBytes += answer.Length;
            if (sending) return;
            sending = true;
            sender = Task.Run(SendPendingAsync);
        }
    }

    private async Task SendPendingAsync()
    {
        while (true)
        {
            byte[]? answer;
            lock (pending)
                if (!pending.TryDequeue(out answer))
                {
                    sending = false;
                    return;
                }
            try
            {
                await open.Task.WaitAsync(stop).ConfigureAwait(false);
                await send(answer, stop).ConfigureAwait(false);
                lock (pending) pendingBytes -= answer.Length;
            }
            catch (Exception)
            {
                // Shutdown, a closed pipe or a program that does not read: what is still pending is stale.
                lock (pending)
                {
                    pending.Clear();
                    pendingBytes = 0;
                    sending = false;
                }
                return;
            }
        }
    }
}
