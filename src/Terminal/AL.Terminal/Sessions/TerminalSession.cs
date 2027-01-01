using System.Text;
using AL.Session.Contracts;

namespace AL.Terminal;

public sealed partial class TerminalSession : ITerminalSession, ITerminalHistory
{
    private static readonly TimeSpan StopPatience = TimeSpan.FromSeconds(5);
    private readonly object lifecycle = new();
    private readonly object screenGate = new();
    private readonly SemaphoreSlim inputGate = new(1, 1);
    private readonly CancellationTokenSource stopInput = new();
    private readonly ITerminalProcess process;
    private readonly TerminalScreen screen;
    private readonly ProgramResponder responder;
    private readonly int shellProcesses;
    private readonly Task drain;
    private Task? stopPrograms, disposal;
    private TerminalFrame? lastFrame;
    private TaskCompletionSource? changed;

    public Task ChangedAfterAsync(long offset)
    {
        lock (screenGate)
        {
            EnsureReadable();
            if (screen.VisibleOffset != offset) return Task.CompletedTask;
            var next = (changed ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
            // A held frame also changes when its time runs out, even without further output.
            return screen.HeldFor is { } held
                ? Task.WhenAny(next, Task.Delay(held + TimeSpan.FromMilliseconds(5)))
                : next;
        }
    }

    private void SignalUnderScreenLock()
    {
        changed?.TrySetResult();
        changed = null;
    }

    /// <param name="shellProcesses">
    /// How many processes an idle shell has. Zero when this is no shell, or its programs run outside the job.
    /// </param>
    internal TerminalSession(int columns, int rows, Func<Action<Stream>, ITerminalProcess> start,
        int shellProcesses = 0, int scrollbackLines = TerminalHistoryPage.Capacity)
    {
        this.shellProcesses = shellProcesses;
        screen = new(columns, rows, scrollbackLines);
        responder = new(SendAnswerAsync, stopInput.Token);
        try
        {
            process = start(Drain);
            drain = process.Drain;
            responder.Open();
        }
        catch
        {
            stopInput.Cancel();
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
                return screen.VisibleOffset;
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

    /// <summary>The processes of an idle shell. Zero when AL can never tell that this terminal is idle.</summary>
    internal int ShellProcesses => shellProcesses;

    /// <summary>
    /// True only when the shell has no child process and waits at its prompt. The output of a program can forge a prompt
    /// mark, so the prompt alone never makes a terminal idle; a script or a builtin runs inside the shell, so the lack
    /// of a child process alone does not either. False with a child process, and null when AL cannot tell.
    /// </summary>
    public bool? IsIdle
    {
        get
        {
            if (shellProcesses <= 0 || HasExited || process.ProcessCount is not { } running) return null;
            if (running > shellProcesses) return false;
            lock (screenGate) return !drain.IsFaulted && screen.AtPrompt ? true : null;
        }
    }

    public int? ExitCode => process.ExitCode;

    public TerminalFrame? LastFrame
    {
        get
        {
            lock (screenGate) return lastFrame;
        }
    }

    public long Bells
    {
        get
        {
            lock (screenGate) return screen.Bells;
        }
    }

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
            // Before the write, so that no prompt that answers this input is counted as older than it.
            lock (screenGate) screen.Send(text);
            await process.WriteAsync(bytes, write.Token).ConfigureAwait(false);
        }
        finally
        {
            inputGate.Release();
        }
    }

    // Longer than a program needs to read and short enough that a write waiting behind it keeps part of its own time.
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(2);

    private async Task SendAnswerAsync(byte[] answer, CancellationToken stop)
    {
        await inputGate.WaitAsync(stop).ConfigureAwait(false);
        try
        {
            lock (lifecycle) EnsureReadable();
            using var write = CancellationTokenSource.CreateLinkedTokenSource(stop);
            write.CancelAfter(AnswerLimit);
            await process.WriteAsync(answer, write.Token).ConfigureAwait(false);
        }
        finally
        {
            inputGate.Release();
        }
    }

    private void Send(byte[][] answers)
    {
        foreach (var answer in answers)
            responder.Add(answer);
    }

    public void Resize(int columns, int rows)
    {
        ValidateSize(columns, rows);
        byte[][] answers;
        lock (lifecycle)
        {
            EnsureReadable();
            process.Resize(columns, rows);
            lock (screenGate)
            {
                screen.Resize(columns, rows);
                answers = screen.TakeAnswers();
                SignalUnderScreenLock();
            }
        }
        Send(answers);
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

    /// <summary>Null also for a terminal that has ended or failed, so that listing all terminals keeps working.</summary>
    public ProgramReport? ReadProgram()
    {
        if (HasExited) return null;
        lock (screenGate)
        {
            if (drain.IsFaulted) return null;
            ForgetEndedProgram();
            return screen.Program;
        }
    }

    public string? ReadTitle()
    {
        if (HasExited) return null;
        lock (screenGate) return drain.IsFaulted ? null : screen.Title;
    }

    public TerminalSignals ReadSignals()
    {
        lock (screenGate)
        {
            EnsureReadable();
            ForgetEndedProgram();
            return screen.ReadSignals();
        }
    }

    public TerminalPrompts ReadPrompts()
    {
        lock (screenGate)
        {
            EnsureReadable();
            return screen.ReadPrompts();
        }
    }

    // A program that crashed or was stopped did not undo what it set, and the shell would keep it: keys in a form the
    // shell does not read, and an agent that seems to wait. The end of a program causes no output, so readers ask.
    private void ForgetEndedProgram()
    {
        if (shellProcesses > 0 && screen.HoldsProgramState && process.ProcessCount <= shellProcesses) screen.ForgetProgram();
    }

    private void EnsureReadable()
    {
        // This method can run under screenGate. DrainFailed also checks process
        // liveness under lifecycle, so only observe the reader task here.
        if (drain.IsFaulted) drain.GetAwaiter().GetResult();
        ObjectDisposedException.ThrowIf(
            Volatile.Read(ref stopPrograms) is not null || Volatile.Read(ref disposal) is not null, this);
    }

    public Task StopProgramsAsync()
    {
        lock (lifecycle)
        {
            if (disposal is not null) return stopPrograms ?? disposal;
            return stopPrograms ??= Task.Run(StopProgramsCoreAsync);
        }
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
                byte[][] answers;
                lock (screenGate)
                {
                    var held = screen.Held;
                    screen.Feed(bytes.AsSpan(0, count));
                    answers = screen.TakeAnswers();
                    // Readers have nothing new while the same frame stays held.
                    if (held is null || !ReferenceEquals(held, screen.Held))
                        SignalUnderScreenLock();
                }
                Send(answers);
            }
        }
        finally
        {
            lock (screenGate)
            {
                screen.ProgramExited();
                SignalUnderScreenLock();
            }
        }
    }

    private async Task StopInputAsync()
    {
        stopInput.Cancel();
        // Wait for the active write. New writers see the stop or disposal in EnsureReadable.
        await inputGate.WaitAsync().ConfigureAwait(false);
        inputGate.Release();
        await responder.Completion.ConfigureAwait(false);
    }

    private async Task StopProgramsCoreAsync()
    {
        try { await StopInputAsync().ConfigureAwait(false); }
        finally { await StopProcessesAsync().ConfigureAwait(false); }
    }

    // Windows cannot end a process that hangs in a driver, and that must not hold whoever waits for the close.
    private async Task StopProcessesAsync()
    {
        using var limit = new CancellationTokenSource();
        try { await process.StopProgramsAsync(limit.Token).WaitAsync(StopPatience).ConfigureAwait(false); }
        // Ends the waiting of a stop that was given up.
        finally { await limit.CancelAsync().ConfigureAwait(false); }
    }

    private async Task CloseAsync()
    {
        var gaveUp = false;
        try
        {
            if (stopPrograms is { } stopping)
            {
                try { await stopping.ConfigureAwait(false); }
                catch when (stopping.IsFaulted)
                {
                    // StopProgramsAsync reports this to its caller.
                    gaveUp = stopping.Exception?.InnerException is TimeoutException;
                }
            }
            else await StopInputAsync().ConfigureAwait(false);
        }
        finally
        {
            try
            {
                stopInput.Dispose();
                var closing = process.DisposeAsync().AsTask();
                // A program that could not be ended may also keep its console from ending.
                await (gaveUp ? closing.WaitAsync(StopPatience) : closing).ConfigureAwait(false);
            }
            finally
            {
                lock (screenGate)
                {
                    SignalUnderScreenLock();
                    // Only now has all output arrived: closing the console releases what the program printed last.
                    if (drain.IsCompletedSuccessfully) lastFrame = screen.Snapshot(-1);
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
