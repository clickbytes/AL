using AL.Runtime.Broker;

// Virtual service completions. No transport, wall clock or OS scheduling.
internal static class BudgetModel
{
    internal static async Task Run()
    {
        foreach (var spread in new[] { 0, 150, 750 })
        {
            foreach (bool full in new[] { false, true })
            {
                var data = new ConnectionBudget(ConnectionBudget.Measurements);
                var control = new ConnectionBudget(ConnectionBudget.Status);
                for (int wave = 1; wave <= 5; wave++)
                    await CheckWave(data, control, full, spread, wave);
            }
        }
    }

    private static async Task CheckWave(ConnectionBudget data, ConnectionBudget control,
        bool full, int spread, int wave)
    {
        const int ttl = ConnectionBudget.ServiceMilliseconds;
        var pending = new List<(int Due, TaskCompletionSource Work)>();
        void Schedule(ConnectionBudget lane, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var work = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                pending.Add((ttl - spread * i / (count - 1), work));
                lane.Track(work.Task);
            }
            if (lane.Available || lane.IsIdle) throw new Exception("Premature capacity");
        }
        Schedule(data, 16);
        if (full) Schedule(control, 4);
        var watched = new List<Task>();
        data.Watch(watched);
        control.Watch(watched);
        var drain = Task.WhenAll(data.DrainAsync(), control.DrainAsync());
        if (drain.IsCompleted || watched.Count != pending.Count ||
            !watched.SequenceEqual(pending.Select(p => p.Work.Task))) throw new Exception("Service accounting");

        int busy = 0, first = -1, empty = -1;
        for (int t = 0; t <= 6000; t += 250)
        {
            foreach (var item in pending)
                if (item.Due <= t && item.Due > t - 250) item.Work.SetResult();
            await data.CollectAsync();
            await control.CollectAsync();
            if (data.IsIdle && control.IsIdle && empty < 0) empty = t;
            if (control.Available)
            {
                if (first < 0) first = t;
                control.Track(Task.CompletedTask);
                await control.CollectAsync();
            }
            else
            {
                if (first >= 0 || !full) throw new Exception("Control regression");
                busy++;
            }
        }

        if (empty != 4000 || first != (full ? ((4000 - spread + 249) / 250) * 250 : 0)
            || busy * 250 != first || watched.Any(t => !t.IsCompletedSuccessfully))
            throw new Exception("Unexpected simulated recovery");
        await drain.WaitAsync(TimeSpan.FromSeconds(1));
        foreach (var lane in new[] { data, control })
        {
            lane.Track(Task.CompletedTask);
            await lane.CollectAsync();
            if (!lane.IsIdle) throw new Exception("Carry-over");
        }
        Console.WriteLine($"MODEL spreadMs={spread} wave={wave} tasks={pending.Count} busy={busy} " +
            $"ok={25-busy} firstMs={first} emptyMs={empty} drained=true");
    }
}
