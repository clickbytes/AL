using System.Diagnostics;

namespace AL.Desktop;

/// <summary>
/// The place of this start among the processes of one user: the one that runs, one that handed its request over to
/// it, or one on its own because the running one did not answer. The running one is never ended.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    internal const string Unanswered = "AL is already running but did not answer, so this one runs on its own. " +
        "Both save the same sessions: close the other one.";
    /// <summary>How long a running process has to answer.</summary>
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(3);
    // A process that said it is ending gives the mutex back soon, so it is worth waiting for.
    private static readonly TimeSpan EndingPatience = TimeSpan.FromSeconds(10);

    private readonly string name;
    private readonly InstanceElection? election;
    private InstanceListener? listener;

    private SingleInstance(string name, InstanceElection? election)
    {
        this.name = name;
        this.election = election;
    }

    /// <summary>The running process opened a window, so this one has nothing left to do.</summary>
    internal bool HandedOver { get; private init; }

    /// <summary>What the window of this start has to say, or null.</summary>
    internal string? Notice { get; private init; }

    /// <summary>Whether later starts come to this process.</summary>
    internal bool Elected => election is not null;

    /// <summary>Synchronous: the calling thread owns the mutex from then on and must dispose the result.</summary>
    internal static SingleInstance Claim(string name, TimeSpan? patience = null)
    {
        var election = new InstanceElection(name);
        var limit = patience ?? Patience;
        var ending = false;
        var clock = Stopwatch.StartNew();
        while (true)
        {
            if (election.TryTake()) return new(name, election);
            var answer = InstanceClient.AskAsync(name, limit - clock.Elapsed).GetAwaiter().GetResult();
            if (answer == InstanceAnswer.Opened)
            {
                election.Dispose();
                return new(name, null) { HandedOver = true };
            }
            if (answer == InstanceAnswer.Refused)
            {
                ending = true;
                if (patience is null) limit = EndingPatience;
            }
            if (clock.Elapsed >= limit) break;
            Thread.Sleep(50);
        }
        election.Dispose();
        return new(name, null) { Notice = ending ? null : Unanswered };
    }

    /// <summary>Opens windows for later starts until disposed. Only the elected process listens.</summary>
    internal void Listen(Func<CancellationToken, Task<bool>> open)
    {
        if (election is null) return;
        try { listener = new InstanceListener(name, open); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Later starts cannot reach this process: {0}", failure.Message);
        }
    }

    // The listener goes first, so that the next process never finds both the old pipe and a free mutex.
    public void Dispose()
    {
        listener?.Dispose();
        election?.Dispose();
    }
}
