using System.Diagnostics;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>One read-only attachment keeps following the chosen process when the user switches screens.</summary>
internal static class TerminalWatch
{
    internal static async Task<WatchResult> FollowAsync(SessionController observer, OverviewTarget target,
        OutputWatchCondition condition, AgentStates states, CancellationToken token)
    {
        var clock = Stopwatch.StartNew();
        var id = target.Session.Id;
        AgentStatus? Report() => states.Reported?.GetValueOrDefault(id);
        EndedTerminal? ended = null;
        void Finished(EndedTerminal end)
        {
            if (end.Generation == target.Generation && end.Session.Id == id) ended = end;
        }

        observer.TerminalEnded += Finished;
        try
        {
            await observer.StartAsync();
            token.ThrowIfCancellationRequested();
            if (observer.Generation != target.Generation) return Lost();
            await observer.AttachAsync(id, expectedGeneration: target.Generation);
            var nextIdleCheck = TimeSpan.Zero;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (!observer.Connected || observer.Generation != target.Generation) return Lost();
                var report = Report();
                var frame = ended?.End?.Frame ?? ended?.Seen ?? observer.Frame;
                if (observer.Current is { Exited: false } live && !target.Matches(observer.Generation, live)) return Lost();
                var result = condition.NeedsScan(frame)
                    ? await Task.Run(() => condition.Check(frame, report, clock.Elapsed), token)
                    : condition.Check(frame, report, clock.Elapsed);
                if (result is not null) return result;
                if (ended is not null) return condition.End(ended.End);
                if (observer.Current is not { Exited: false })
                    return condition.End(await observer.ReadEndAsync(id));
                if (condition.WatchPrompt && clock.Elapsed >= nextIdleCheck)
                {
                    if (condition.CheckIdle(await observer.ReadIdleAsync(id)) is { } backAtPrompt) return backAtPrompt;
                    nextIdleCheck = clock.Elapsed + TimeSpan.FromSeconds(1);
                }
                await Task.Delay(TimeSpan.FromMilliseconds(300), token);
            }
        }
        finally { observer.TerminalEnded -= Finished; }

        static WatchResult Lost() => new("Watch stopped. Terminal connection changed.", NoticeSeverity.Warning);
    }
}
