using System.Runtime.InteropServices;
using System.Text;
using AL.Session.Contracts;
using Microsoft.Win32.SafeHandles;

namespace AL.Terminal;

public sealed partial class TerminalSession : ITerminalSession
{
    private readonly object lifecycle = new();
    private readonly object screenGate = new();
    private readonly SemaphoreSlim inputGate = new(1, 1);
    private readonly CancellationTokenSource stopInput = new();
    private readonly SafeFileHandle job;
    private readonly SafeProcessHandle process;
    private readonly ConsolePipes pipes;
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

    private TerminalSession(ProcessLaunch launch, int columns, int rows, CancellationToken ct, CappedJobLimits? extensionLimits = null)
    {
        cpuCeiling = extensionLimits?.CpuBasisPoints ?? ShellProcess.DefaultCpuBasisPoints;
        requestedMemoryBytes = extensionLimits?.MemoryBytes ?? ShellProcess.RequestedMemoryBytes;
        requestedProcesses = extensionLimits?.Processes ?? ShellProcess.RequestedProcesses;
#if AL_MEASURE_UNCAPPED
        requestedCpuBasisPoints = extensionLimits?.CpuBasisPoints;
#else
        requestedCpuBasisPoints = cpuCeiling;
#endif
        screen = new(columns, rows);
        try
        {
            job = extensionLimits is { } limits ? ShellProcess.CreateCappedJob(limits) : ShellProcess.CreateJob();
            try
            {
                pipes = ConsolePipes.Open((short)columns, (short)rows);
                try
                {
                    drain = Task.Factory.StartNew(Drain, CancellationToken.None,
                        TaskCreationOptions.LongRunning, TaskScheduler.Default);
                }
                catch
                {
                    pipes.Input.Dispose();
                    pipes.Output.Dispose();
                    pipes.Handle.Dispose();
                    throw;
                }
                try
                {
                    (process, ProcessId, StartedUtcTicks) = ShellProcess.Launch(pipes.Handle, job, launch, ct,
                        verifyMembership: extensionLimits.HasValue);
                }
                catch
                {
                    job.Dispose();
                    pipes.Handle.Dispose();
                    pipes.Input.Dispose();
                    drain.GetAwaiter().GetResult();
                    throw;
                }
            }
            catch
            {
                job.Dispose();
                throw;
            }
        }
        catch
        {
            screen.Dispose();
            stopInput.Dispose();
            throw;
        }
    }

    public int ProcessId { get; }
    public long StartedUtcTicks { get; }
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
                return disposal is not null || Native.WaitForSingleObject(process, 0) == 0;
        }
    }

    public static Task<TerminalSession> StartAsync(string shell, int columns, int rows, CancellationToken ct)
    {
        ValidateSize(columns, rows);
        var (executable, arguments) = ShellCatalog.Resolve(shell);
        return Task.Run(() => new TerminalSession(ShellProcess.PrepareShell(executable, arguments), columns, rows, default), ct);
    }

    internal static Task<TerminalSession> StartInFolderAsync(string shell, string workingDirectory, int columns, int rows,
        CancellationToken ct)
    {
        ValidateSize(columns, rows);
        var (executable, arguments) = ShellCatalog.Resolve(shell);
        return Task.Run(() =>
        {
            if (!RecoveryFolder.IsAvailable(workingDirectory)) throw new ArgumentException("invalid_working_directory", nameof(workingDirectory));
            var launch = ShellProcess.PrepareShell(executable, arguments, Path.GetFullPath(workingDirectory));
            return new TerminalSession(launch, columns, rows, ct);
        }, ct);
    }

    internal static Task<TerminalSession> StartCommandAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct) =>
        StartProcessAsync(executable, arguments, workingDirectory, columns, rows, ct);

    internal static Task<TerminalSession> StartExtensionAsync(string executable, string capabilityId, string workingDirectory,
        CappedJobLimits limits, int columns, int rows, CancellationToken ct) =>
        StartProcessAsync(executable, ["--al-terminal-session", capabilityId], workingDirectory, columns, rows, ct, limits);

    private static Task<TerminalSession> StartProcessAsync(string executable, string[] arguments, string workingDirectory,
        int columns, int rows, CancellationToken ct, CappedJobLimits? extensionLimits = null)
    {
        ValidateSize(columns, rows);
        ct.ThrowIfCancellationRequested();
        var launch = CommandLaunch.Prepare(executable, arguments, workingDirectory);
        return Task.Run(() => new TerminalSession(launch, columns, rows, ct, extensionLimits), ct);
    }

    public async Task WriteAsync(string text, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(text);
        await inputGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            EnsureReadable();
            using var write = CancellationTokenSource.CreateLinkedTokenSource(ct, stopInput.Token);
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            await pipes.Input.WriteAsync(bytes.AsMemory(), write.Token).ConfigureAwait(false);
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
            Marshal.ThrowExceptionForHR(Native.ResizePseudoConsole(pipes.Handle,
                new((short)columns, (short)rows)));
            lock (screenGate)
            {
                screen.Resize(columns, rows);
                SignalUnderScreenLock();
            }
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

    private void Drain()
    {
        using var output = pipes.Output;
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
            await inputGate.WaitAsync().ConfigureAwait(false);
            try
            {
                pipes.Input.Dispose();
            }
            finally
            {
                inputGate.Release();
            }
        }
        finally
        {
            try
            {
                stopInput.Dispose();
                job.Dispose();
                pipes.Handle.Dispose();
                await drain.ConfigureAwait(false);
            }
            finally
            {
                lock (screenGate)
                {
                    SignalUnderScreenLock();
                    screen.Dispose();
                }
                process.Dispose();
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
