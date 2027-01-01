using System.Diagnostics;

namespace AL.Desktop;

/// <summary>How long a start waits for the process that holds the election.</summary>
/// <param name="Silent">For one that has not shown that it lives.</param>
/// <param name="Starting">For one that answered the connection: it lives and may still be starting.</param>
/// <param name="Ending">For one that said it is ending. It gives the election back soon.</param>
internal sealed record InstancePatience(TimeSpan Silent, TimeSpan Starting, TimeSpan Ending)
{
    internal static readonly InstancePatience Usual =
        new(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(10));
}

/// <summary>
/// The place of this start among the processes of one user: the one that runs, one that handed its request over to
/// it, or one on its own because the running one did not answer. The running one is never ended.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    internal const string Unanswered = "AL is already running but did not answer, so this one runs on its own. " +
        "Both save the same sessions: close the other one.";
    internal const string StillClosing = "AL was still closing, so this one runs beside it. " +
        "Both save the same sessions until the other one has ended.";

    private readonly string name;
    private readonly InstanceElection election;
    private readonly TaskCompletionSource<Func<CancellationToken, Task<bool>>> windows =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private InstanceListener? listener;
    private bool disposed;

    private SingleInstance(string name)
    {
        this.name = name;
        election = new(name);
    }

    /// <summary>The running process opened a window, so this one has nothing left to do.</summary>
    internal bool HandedOver { get; private set; }

    /// <summary>What the window of this start has to say, or null.</summary>
    internal string? Notice { get; private set; }

    /// <summary>Whether later starts come to this process.</summary>
    internal bool Elected => election.Held;

    /// <summary>Synchronous: the calling thread owns the mutex from then on and must dispose the result.</summary>
    internal static SingleInstance Claim(string name, InstancePatience? patience = null)
    {
        var claim = new SingleInstance(name);
        var wait = patience ?? InstancePatience.Usual;
        var limit = wait.Silent;
        var ending = false;
        var clock = Stopwatch.StartNew();
        while (claim.SeekElection())
        {
            var answer = InstanceClient.AskAsync(name, limit - clock.Elapsed, wait.Starting).GetAwaiter().GetResult();
            if (answer == InstanceAnswer.Opened)
            {
                claim.Dispose();
                claim.HandedOver = true;
                break;
            }
            if (answer == InstanceAnswer.Refused && !ending)
            {
                ending = true;
                limit = clock.Elapsed + wait.Ending;
            }
            if (clock.Elapsed >= limit)
            {
                claim.Notice = ending ? StillClosing : Unanswered;
                break;
            }
            Thread.Sleep(50);
        }
        return claim;
    }

    /// <summary>
    /// Takes the election if nobody holds it, and listens from then on. False once there is nothing left to try. A
    /// process on its own calls it from time to time, on the thread of Claim, which then owns the mutex.
    /// </summary>
    internal bool SeekElection()
    {
        if (disposed) return false;
        if (!election.TryTake()) return true;
        Listen();
        return false;
    }

    /// <summary>
    /// The interface is up: callers get their window from <paramref name="open"/>. It answers false because AL is
    /// ending, and its token is cancelled when the caller has left.
    /// </summary>
    internal void Serve(Func<CancellationToken, Task<bool>> open) => windows.TrySetResult(open);

    // The listener goes first, so that the next process never finds both the old pipe and a free mutex.
    public void Dispose()
    {
        disposed = true;
        listener?.Dispose();
        election.Dispose();
    }

    private void Listen()
    {
        if (listener is not null) return;
        try { listener = new InstanceListener(name, OpenAsync); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Later starts cannot reach this process: {0}", failure.Message);
        }
    }

    // The pipe is there from the election on, so a caller can come while this process is still starting.
    private async Task<bool> OpenAsync(CancellationToken caller)
    {
        var open = await windows.Task.WaitAsync(caller);
        return await open(caller);
    }
}
