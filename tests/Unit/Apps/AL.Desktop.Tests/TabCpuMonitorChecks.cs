using AL.Desktop;

internal static class TabCpuMonitorChecks
{
    internal static async Task RunAsync()
    {
        await CancelsWithoutOverlappingAsync();
        await RecoversAfterFailureAsync();
        await RespectsVisibleWorkAsync();
    }

    private static async Task CancelsWithoutOverlappingAsync()
    {
        var owner = new PartOwner();
        var clock = owner.Own(new TabCpuClock());
        var request = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken observed = default;
        var started = 0;
        Task Read(CancellationToken token)
        {
            started++;
            observed = token;
            return request.Task;
        }

        var first = clock.TickAsync(Read);
        var second = clock.TickAsync(Read);
        Check(!first.IsCompleted && second.IsCompletedSuccessfully && started == 1, "overlapping tick skipped");
        await owner.DisposeAsync();
        Check(observed.IsCancellationRequested, "closing cancels the active read");
        request.SetResult();
        await first;
        clock.Dispose();
        await clock.TickAsync(Read);
        Check(started == 1, "no read after closing");
    }

    private static async Task RecoversAfterFailureAsync()
    {
        using var clock = new TabCpuClock();
        var resumed = false;
        try { await clock.TickAsync(_ => Task.FromException(new IOException("read"))); }
        catch (IOException)
        {
            await clock.TickAsync(_ => { resumed = true; return Task.CompletedTask; });
        }
        Check(resumed, "a failed read does not block the next tick");
    }

    private static async Task RespectsVisibleWorkAsync()
    {
        await using var host = new SessionController();
        var window = new StandInWindow(host);
        var life = new StandInLife();
        using var monitor = new TabCpuMonitor(window, life);
        var refreshes = 0;
        var state = new TabCpuState(true, true, false, false);
        var display = new TabCpuDisplay(() => state,
            (_, _, _) => throw new InvalidOperationException("The window has no terminals."), () => refreshes++);
        await monitor.SampleAsync(display, default);
        Check(refreshes == 1, "visible terminal refreshes");
        state = state with { PageVisible = true };
        await monitor.SampleAsync(display, default);
        Check(refreshes == 1, "another page pauses sampling");
        state = state with { OnResources = true };
        await monitor.SampleAsync(display, default);
        Check(refreshes == 2, "Resources still refreshes");
        state = state with { Active = false };
        await monitor.SampleAsync(display, default);
        state = state with { Active = true, Visible = false };
        await monitor.SampleAsync(display, default);
        state = state with { Visible = true };
        await monitor.SampleAsync(display, new CancellationToken(true));
        var calls = 0;
        await monitor.SampleAsync(display with { State = () => state with { Active = ++calls == 1 } }, default);
        life.Ending = true;
        await monitor.SampleAsync(display, default);
        Check(refreshes == 2, "inactive, hidden, cancelled and closing windows receive no refresh");
        Check(TabCpuMonitor.Target(window.Panes, Guid.NewGuid(), Guid.NewGuid()).Key is null,
            "a stale pane contributes no reading");
    }

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Tab CPU sampling: " + what);
    }
}
