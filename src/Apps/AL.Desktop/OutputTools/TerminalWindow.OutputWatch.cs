namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private sealed record WatchedTerminal(OverviewTarget Target, Guid? Screen, Guid? Pane, string Label, string Condition)
    {
        internal CancellationTokenSource Cancellation { get; } = new();
        internal System.Diagnostics.Stopwatch Clock { get; } = System.Diagnostics.Stopwatch.StartNew();
    }

    private WatchedTerminal? watched;

    private async Task WatchTerminalAsync()
    {
        var source = ActiveController;
        if (tools.IsVisible || source.Current is not { Exited: false } session || source.Frame is null)
        {
            Refuse("Open a live terminal to start a watch.");
            return;
        }
        var current = CaptureLocationTarget();
        var label = $"{ShellName(session.Shell)} · PID {session.ProcessId}";
        var previous = watched;
        var request = await OutputWatchDialog.ChooseAsync(Dialogs, label, previous?.Label, () => StopWatch(previous));
        if (request is null) return;
        if (!current() || source.Frame is not { } frame) { Refuse(CommandAvailability.Outdated); return; }
        var status = Services.AgentStates.Reported?.GetValueOrDefault(session.Id);
        var accepted = DateTime.UtcNow.Ticks;
        var condition = await Task.Run(() => new OutputWatchCondition(request, frame, status, accepted));
        if (!current()) { Refuse(CommandAvailability.Outdated); return; }
        var description = request.Kind switch
        {
            OutputWatchKind.Finished => "Command finished",
            OutputWatchKind.Failed => "Command failed",
            OutputWatchKind.Waiting => "Waiting for input",
            OutputWatchKind.Quiet => $"No output for {request.Seconds} seconds",
            _ => "Matching output"
        };
        var watch = new WatchedTerminal(new(source.Generation, session), displayedTab, ActiveLayout?.ActivePaneId, label, description);
        watched?.Cancellation.Cancel();
        watched = watch;
        RefreshDockWatch();
        Notify($"Watching {label}.", NoticeSeverity.Information, new NoticeAction("Stop watch", () =>
        {
            StopWatch(watch);
            return Task.CompletedTask;
        }));
        _ = UiCommand.RunAsync(() => ObserveOutputAsync(watch, condition), "Watch terminal");
    }

    private void StopWatch(WatchedTerminal? watch)
    {
        if (watch is null || !ReferenceEquals(watched, watch)) return;
        watched = null;
        watch.Cancellation.Cancel();
        Notify($"Stopped watching {watch.Label}.", NoticeSeverity.Information);
    }

    private async Task ObserveOutputAsync(WatchedTerminal watch, OutputWatchCondition condition)
    {
        void Cancel(object? sender, EventArgs e) => watch.Cancellation.Cancel();
        Closed += Cancel;
        try
        {
            await using var observer = NewPaneController();
            var result = await TerminalWatch.FollowAsync(observer, watch.Target, condition, Services.AgentStates,
                watch.Cancellation.Token);
            if (closing || !ReferenceEquals(watched, watch) || watch.Cancellation.IsCancellationRequested) return;
            watched = null;
            Notify($"{watch.Label} · {result.Message} · Watched for {(int)watch.Clock.Elapsed.TotalSeconds} s", result.Severity,
                new NoticeAction("Go to terminal", () => GoToWatchedAsync(watch)));
        }
        catch (OperationCanceledException) when (watch.Cancellation.IsCancellationRequested) { }
        finally
        {
            Closed -= Cancel;
            if (ReferenceEquals(watched, watch)) watched = null;
            if (!closing) RefreshDockWatch();
            watch.Cancellation.Dispose();
        }
    }

    private async Task GoToWatchedAsync(WatchedTerminal watch)
    {
        var target = watch.Target;
        var id = target.Session.Id;
        if (!CommandsAvailable || !controller.Connected || controller.Generation != target.Generation)
        {
            Refuse(CommandAvailability.Outdated);
            return;
        }
        if (FindSessionView(id) is { } visible && visible.Window.controller.Generation == target.Generation)
        {
            await GoToSessionAsync(id);
            return;
        }
        // A terminal that failed can leave a kept pane without a live binding.
        if (watch.Screen is Guid screen && watch.Pane is Guid pane && Kept(screen, pane))
        {
            tools.ReturnToTerminal();
            BringForward();
            await SelectViewAsync(screen);
            if (displayedTab == screen && Kept(screen, pane)) FocusPane(pane);
            return;
        }
        if (controller.Sessions.Any(session => target.Matches(controller.Generation, session))) await SelectAsync(id);
        else Refuse("This terminal is no longer available.");

        bool Kept(Guid screenId, Guid paneId) => restoredPaneBindings.GetValueOrDefault(paneId)?.Session is { } kept &&
            kept.OwnerGeneration == target.Generation && kept.SessionId == id &&
            layouts.GetValueOrDefault(screenId)?.Panes.Any(p => p.PaneId == paneId && p.SessionId is null) == true;
    }
}
