namespace AL.Desktop;

internal sealed record WatchedTerminal(OverviewTarget Target, Guid? Screen, Guid? Pane, string Label, string Condition)
{
    internal CancellationTokenSource Cancellation { get; } = new();
    internal System.Diagnostics.Stopwatch Clock { get; } = System.Diagnostics.Stopwatch.StartNew();
}

/// <summary>One watch per window. A late observation cannot stop or update its replacement.</summary>
internal sealed class TerminalWatchController(IActivePane active, IPanes panes, IWindowLife life, IDialogs dialogs,
    INotices notices, WorkspaceToolHost pages, AgentStates states, Func<SessionController> observerFactory,
    Action refresh, Func<WatchedTerminal, Task> goTo) : IDisposable
{
    internal WatchedTerminal? Current { get; private set; }

    public void Dispose()
    {
        var pending = Current;
        Current = null;
        pending?.Cancellation.Cancel();
    }

    internal async Task WatchTerminalAsync()
    {
        var source = active.Controller;
        if (pages.IsVisible || source.Current is not { Exited: false } session || source.Frame is null)
        {
            notices.Refuse("Open a live terminal to start a watch.");
            return;
        }
        var current = active.Capture();
        var label = $"{WorkspaceStyle.ProfileLabel(session.Shell)} · PID {session.ProcessId}";
        var previous = Current;
        var request = await OutputWatchDialog.ChooseAsync(dialogs, label, previous?.Label, () => StopWatch(previous));
        if (request is null) return;
        if (!current() || source.Frame is not { } frame) { notices.Refuse(CommandAvailability.Outdated); return; }
        var status = states.Reported?.GetValueOrDefault(session.Id);
        var accepted = DateTime.UtcNow.Ticks;
        var condition = await Task.Run(() => new OutputWatchCondition(request, frame, status, accepted));
        if (life.Ending) return;
        if (!current()) { notices.Refuse(CommandAvailability.Outdated); return; }
        var description = request.Kind switch
        {
            OutputWatchKind.Finished => "Command finished",
            OutputWatchKind.Failed => "Command failed",
            OutputWatchKind.Waiting => "Waiting for input",
            OutputWatchKind.Quiet => $"No output for {request.Seconds} seconds",
            _ => "Matching output"
        };
        var watch = new WatchedTerminal(new(source.Generation, session), panes.DisplayedScreen, panes.ActiveLayout?.ActivePaneId, label, description);
        Current?.Cancellation.Cancel();
        Current = watch;
        refresh();
        notices.Post($"Watching {label}.", NoticeSeverity.Information, new NoticeAction("Stop watch", () =>
        {
            StopWatch(watch);
            return Task.CompletedTask;
        }));
        _ = UiCommand.RunAsync(() => ObserveOutputAsync(watch, condition), "Watch terminal");
    }

    internal void StopWatch(WatchedTerminal? watch)
    {
        if (watch is null || !ReferenceEquals(Current, watch)) return;
        Current = null;
        watch.Cancellation.Cancel();
        notices.Post($"Stopped watching {watch.Label}.", NoticeSeverity.Information);
    }

    private async Task ObserveOutputAsync(WatchedTerminal watch, OutputWatchCondition condition)
    {
        try
        {
            await using var observer = observerFactory();
            var result = await TerminalWatch.FollowAsync(observer, watch.Target, condition, states,
                watch.Cancellation.Token);
            if (life.Ending || !ReferenceEquals(Current, watch) || watch.Cancellation.IsCancellationRequested) return;
            Current = null;
            notices.Post($"{watch.Label} · {result.Message} · Watched for {(int)watch.Clock.Elapsed.TotalSeconds} s", result.Severity,
                new NoticeAction("Go to terminal", () => goTo(watch)));
        }
        catch (OperationCanceledException) when (watch.Cancellation.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(Current, watch)) Current = null;
            if (!life.Ending) refresh();
            watch.Cancellation.Dispose();
        }
    }
}
