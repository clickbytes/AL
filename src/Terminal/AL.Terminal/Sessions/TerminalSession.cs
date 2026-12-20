using System.Text;
using AL.Session.Contracts;

namespace AL.Terminal;

public sealed partial class TerminalSession : ITerminalSession, ITerminalHistory
{
    private readonly object lifecycle = new();
    private readonly object screenGate = new();
    private readonly SemaphoreSlim inputGate = new(1, 1);
    private readonly CancellationTokenSource stopInput = new();
    private readonly ITerminalProcess process;
    private readonly TerminalScreen screen;
    private readonly Task drain;
    private Task? disposal;
    private TaskCompletionSource? changed;

    public Task ChangedAfterAsync(long offset)
    {
        lock (screenGate)
        {
            EnsureReadable();
            if (screen.Offset != offset) return Task.CompletedTask;
            return (changed ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
        }
    }

    private void SignalUnderScreenLock()
    {
        changed?.TrySetResult();
        changed = null;
    }

    internal TerminalSession(int columns, int rows, Func<Action<Stream>, ITerminalProcess> start)
    {
        screen = new(columns, rows);
        try
        {
            process = start(Drain);
            drain = process.Drain;
        }
        catch
        {
            screen.Dispose();
            stopInput.Dispose();
            throw;
        }
    }

    public int ProcessId => process.ProcessId;
    public long StartedUtcTicks => process.StartedUtcTicks;
    public bool DrainFailed => drain.IsFaulted ||
        (drain.IsCompletedSuccessfully && !HasExited);
    public long Offset
    {
        get
        {
            lock (screenGate)
            {
                EnsureReadable();
                return screen.Offset;
            }
        }
    }

    public bool HasExited
    {
        get
        {
            lock (lifecycle)
                return disposal is not null || process.HasExited;
        }
    }

    public int? ExitCode => process.ExitCode;

    public async Task WriteAsync(string text, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(text);
        await inputGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // DisposeAsync publishes the shutdown task under this lock before
            // another writer can enter, even if CloseAsync has already started.
            lock (lifecycle) EnsureReadable();
            using var write = CancellationTokenSource.CreateLinkedTokenSource(ct, stopInput.Token);
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            await process.WriteAsync(bytes, write.Token).ConfigureAwait(false);
        }
        finally
        {
            inputGate.Release();
        }
    }

    public void Resize(int columns, int rows)
    {
        ValidateSize(columns, rows);
        lock (lifecycle)
        {
            EnsureReadable();
            process.Resize(columns, rows);
            lock (screenGate)
            {
                screen.Resize(columns, rows);
                SignalUnderScreenLock();
            }
        }
    }

    public TerminalHistoryPage ReadPage(long offset, int before, int count)
    {
        lock (screenGate)
        {
            EnsureReadable();
            return screen.ReadPage(offset, before, count);
        }
    }

    public TerminalFrame Snapshot(long after)
    {
        lock (screenGate)
        {
            EnsureReadable();
            return screen.Snapshot(after);
        }
    }

    private void EnsureReadable()
    {
        // This method can run under screenGate. DrainFailed also checks process
        // liveness under lifecycle, so only observe the reader task here.
        if (drain.IsFaulted) drain.GetAwaiter().GetResult();
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposal) is not null, this);
    }

    public ValueTask DisposeAsync()
    {
        lock (lifecycle)
            return new(disposal ??= Task.Run(CloseAsync));
    }

    private void Drain(Stream source)
    {
        using var output = source;
        var bytes = new byte[4096];
        int count;
        try
        {
            while ((count = output.Read(bytes)) != 0)
            {
                lock (screenGate)
                {
                    screen.Feed(bytes.AsSpan(0, count));
                    SignalUnderScreenLock();
                }
            }
        }
        finally
        {
            lock (screenGate)
                SignalUnderScreenLock();
        }
    }

    private async Task CloseAsync()
    {
        try
        {
            stopInput.Cancel();
            // Wait for the active write. New writers see disposal in EnsureReadable.
            await inputGate.WaitAsync().ConfigureAwait(false);
            inputGate.Release();
        }
        finally
        {
            try
            {
                stopInput.Dispose();
                await process.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                lock (screenGate)
                {
                    SignalUnderScreenLock();
                    screen.Dispose();
                }
            }
        }
    }

    private static void ValidateSize(int columns, int rows)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(columns, 240);
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rows, 100);
    }
}
