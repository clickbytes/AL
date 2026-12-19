using AL.Desktop;

internal static class HostListPresenterChecks
{
    internal static async Task RunAsync()
    {
        await ReloadAndOpenAsync();
        await DisposeDuringReloadAsync();
        await DisposeDuringOpenAsync();
        Console.WriteLine("PASS host list retries, stale rows, concurrent actions and disposal");
    }

    private static async Task ReloadAndOpenAsync()
    {
        var old = new HostEntry(21, "Available", [123], true, 100);
        var current = old with { };
        var blocked = new HostEntry(42, "Unavailable", [], false);
        var loads = 0;
        var opens = new List<HostEntry>();
        var reload = new TaskCompletionSource<HostEntry[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var presenter = new HostListPresenter(() => (++loads) switch
        {
            1 => Task.FromException<HostEntry[]>(new IOException("catalog unavailable")),
            2 => Task.FromCanceled<HostEntry[]>(new CancellationToken(canceled: true)),
            3 => Task.FromResult(Array.Empty<HostEntry>()),
            4 => Task.FromResult(new[] { old }),
            _ => reload.Task
        }, entry =>
        {
            opens.Add(entry);
            return opens.Count == 1 ? Task.FromException(new IOException("host changed")) : Task.CompletedTask;
        });

        await presenter.ReloadAsync();
        Require(presenter.State is { Phase: PresentationPhase.Error, Busy: false, Entries.Count: 0 } &&
            presenter.State.Message.Contains("catalog unavailable"), "reload failure permits retry");
        await presenter.ReloadAsync();
        Require(presenter.State is { Phase: PresentationPhase.Cancelled, Busy: false }, "cancelled reload permits retry");
        await presenter.ReloadAsync();
        Require(presenter.State.Phase == PresentationPhase.Empty, "empty inventory");
        await presenter.ReloadAsync();
        Require(presenter.State.Phase == PresentationPhase.Ready, "inventory recovered");

        var pending = presenter.ReloadAsync();
        Require(presenter.State is { Busy: true, Entries.Count: 0 }, "reload clears stale entries immediately");
        Require(presenter.ReloadAsync().IsCompletedSuccessfully && presenter.OpenAsync(old).IsCompletedSuccessfully &&
            loads == 5 && opens.Count == 0, "busy presenter rejects duplicate work");
        reload.SetResult([blocked, current]);
        await pending;
        var rows = presenter.State.Rows(current.Pid).ToArray();
        Require(rows.Length == 2 && rows[0].Current && rows[1].Action == "Unavailable", "current host first");

        // A refresh can produce a value-equal record for the same PID and start time.
        await presenter.OpenAsync(old);
        await presenter.OpenAsync(blocked);
        Require(opens.Count == 0, "stale and unavailable rows cannot launch a host");
        await presenter.OpenAsync(current);
        Require(presenter.State is { Phase: PresentationPhase.Error, Busy: false, Opened: false } &&
            presenter.State.Message.Contains("host changed"), "launch failure permits retry");
        await presenter.OpenAsync(current);
        Require(presenter.State is { Opened: true, Busy: true } && opens.Count == 2 &&
            opens.All(entry => ReferenceEquals(entry, current)), "retry opens only the refreshed row");
        await presenter.OpenAsync(current);
        await presenter.ReloadAsync();
        Require(loads == 5 && opens.Count == 2, "successful launch is terminal");
    }

    private static async Task DisposeDuringReloadAsync()
    {
        var reload = new TaskCompletionSource<HostEntry[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var presenter = new HostListPresenter(() => reload.Task, _ => Task.CompletedTask);
        var changes = 0;
        presenter.Changed += _ => changes++;
        var pending = presenter.ReloadAsync();
        presenter.Dispose();
        reload.SetResult([new HostEntry(17, "Available", [], true)]);
        await pending;
        Require(changes == 1 && presenter.State is { Phase: PresentationPhase.Cancelled, Entries.Count: 0 },
            "late reload cannot repopulate a closed dialog");
    }

    private static async Task DisposeDuringOpenAsync()
    {
        var entry = new HostEntry(33, "Available", [], true);
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        var presenter = new HostListPresenter(() => Task.FromResult(new[] { entry }), _ =>
        {
            attempts++;
            return opened.Task;
        });
        await presenter.ReloadAsync();
        var changes = 0;
        presenter.Changed += _ => changes++;
        var pending = presenter.OpenAsync(entry);
        Require(presenter.OpenAsync(entry).IsCompletedSuccessfully, "busy presenter ignores a duplicate open");
        presenter.Dispose();
        opened.SetResult();
        await pending;
        await presenter.OpenAsync(entry);
        Require(attempts == 1 && changes == 1 && presenter.State is { Phase: PresentationPhase.Cancelled, Opened: false },
            "late launch completion cannot publish success or launch again after disposal");
    }

    private static void Require(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
    }
}
