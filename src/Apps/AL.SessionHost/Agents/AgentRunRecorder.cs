using System.Threading.Channels;
using AL.Agents;
using AL.Session.Contracts;

namespace AL.SessionHost;

/// <summary>
/// Watches the agent processes of this host and saves their runs. One loop does all the work, so nothing here can
/// delay a terminal. A failure costs history, never a session.
/// </summary>
internal sealed class AgentRunRecorder : IAsyncDisposable
{
    private const int MaximumAttempts = 3;
    private static readonly TimeSpan LastQuestion = TimeSpan.FromSeconds(3);

    private readonly AgentRunStore store;
    private readonly TimeSpan interval;
    private readonly TimeSpan retryAfter;
    private readonly Channel<Action> changes = Channel.CreateUnbounded<Action>(new() { SingleReader = true });
    private readonly Dictionary<Guid, Entry> entries = [];
    private readonly CancellationTokenSource stop = new();
    private readonly Task loop;

    internal AgentRunRecorder(AgentRunStore store, TimeSpan? interval = null, TimeSpan? retryAfter = null)
    {
        this.store = store;
        this.interval = interval ?? TimeSpan.FromMilliseconds(500);
        this.retryAfter = retryAfter ?? TimeSpan.FromSeconds(3);
        loop = Task.Run(RunAsync);
    }

    private sealed class Entry(IAgentProcess process, AgentRunStart start, AgentRunLog log)
    {
        internal IAgentProcess Process => process;
        internal AgentRunStart Start => start;
        internal AgentRunLog Log => log;
        // The last one, because an ended process has none.
        internal string? Title { get; set; }
        internal Task<string?>? Question { get; set; }
        internal long QuestionMessage { get; set; }
        internal int Attempts { get; set; }
        internal DateTimeOffset NextAttempt { get; set; }
    }

    internal void Started(IAgentProcess process, AgentRunStart start)
    {
        var now = DateTimeOffset.UtcNow;
        var run = new AgentRun(process.Id, start.Adapter.Id, start.ProfileId, start.Folder, process.ProcessId,
            process.StartedUtcTicks, now, [], StartedWith: start.Conversation);
        changes.Writer.TryWrite(() =>
        {
            entries[run.Id] = new(process, start, new(run));
            store.Save(run);
            store.Prune(now, entries.Keys.ToHashSet());
        });
    }

    internal void Ended(Guid session, SessionEndReason reason)
    {
        var now = DateTimeOffset.UtcNow;
        changes.Writer.TryWrite(() =>
        {
            if (!entries.Remove(session, out var entry)) return;
            AskLast(entry);
            entry.Log.End(reason switch
            {
                SessionEndReason.Exited => AgentRunEnd.Exited,
                SessionEndReason.Closed => AgentRunEnd.Closed,
                SessionEndReason.Shutdown => AgentRunEnd.HostStopped,
                _ => AgentRunEnd.Failed
            }, now);
            store.Save(entry.Log.Run);
        });
    }

    /// <summary>Records what has been reported, then stops.</summary>
    public async ValueTask DisposeAsync()
    {
        changes.Writer.TryComplete();
        await loop;
        stop.Cancel();
    }

    private async Task RunAsync()
    {
        var next = changes.Reader.WaitToReadAsync().AsTask();
        while (true)
        {
            if (entries.Count == 0) await next;
            else await Task.WhenAny(next, Task.Delay(interval));
            if (next.IsCompleted)
            {
                if (!await next) return;
                while (changes.Reader.TryRead(out var change)) Attempt(change);
                next = changes.Reader.WaitToReadAsync().AsTask();
            }
            foreach (var entry in entries.Values) Attempt(() => Observe(entry));
        }
    }

    private static void Attempt(Action work)
    {
        try { work(); }
        catch (Exception failure) when (failure is not OutOfMemoryException) { }
    }

    private void Observe(Entry entry)
    {
        var now = DateTimeOffset.UtcNow;
        var changed = Answer(entry, now);
        entry.Title = entry.Process.Title ?? entry.Title;
        if (entry.Process.Program is { } report && entry.Log.Report(State(report.State), report.ChangedUtcTicks, now))
        {
            changed = true;
            entry.Attempts = 0;
            entry.NextAttempt = now;
        }
        if (entry.Log.NeedsConversation && entry.Question is null && entry.Attempts < MaximumAttempts && now >= entry.NextAttempt)
        {
            entry.Attempts++;
            entry.NextAttempt = now + retryAfter;
            changed |= Ask(entry, now);
        }
        if (changed) store.Save(entry.Log.Run);
    }

    /// <returns>True when the answer was already known.</returns>
    private bool Ask(Entry entry, DateTimeOffset now)
    {
        if (entry.Start.Adapter.Conversations is not { } lookup) return false;
        var clue = new AgentProcessClue(entry.Process.ProcessId, entry.Title);
        if (lookup.Recognize(clue, entry.Log.Known) is { } known)
        {
            return entry.Log.Name(known, entry.Log.Message, now);
        }
        if (!lookup.CanAsk(clue)) return false;
        entry.QuestionMessage = entry.Log.Message;
        entry.Question = Task.Run(() => entry.Start.Ask(clue, stop.Token));
        return false;
    }

    private static bool Answer(Entry entry, DateTimeOffset now)
    {
        if (entry.Question is not { IsCompleted: true } question) return false;
        entry.Question = null;
        if (!question.IsCompletedSuccessfully || question.Result is not { } conversation) return false;
        return entry.Log.Name(conversation, entry.QuestionMessage, now);
    }

    // The loop waits here for a moment. Only the history of other runs is late then.
    private void AskLast(Entry entry)
    {
        var now = DateTimeOffset.UtcNow;
        for (var attempt = 0; attempt < 2 && entry.Log.NeedsConversation; attempt++)
        {
            if (entry.Question is null && (entry.Start.Adapter.Conversations is not { AnswersAfterEnd: true } || Ask(entry, now))) return;
            if (entry.Question is null || !entry.Question.ContinueWith(_ => { }, TaskScheduler.Default).Wait(LastQuestion)) return;
            Answer(entry, now);
        }
    }

    private static AgentRunState State(ProgramState state) => state switch
    {
        ProgramState.Idle => AgentRunState.Idle,
        ProgramState.Working => AgentRunState.Working,
        ProgramState.Blocked => AgentRunState.Waiting,
        ProgramState.Done => AgentRunState.Done,
        _ => AgentRunState.Failed
    };
}
