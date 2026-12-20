using AL.Desktop;

internal static class HostListPresenterChecks
{
    internal static async Task RunAsync()
    {
        await InitialLoadAsync();
        await RefreshRetainsRowsAsync();
        await FailedHostRowsKeepTheirOwnActionsAsync();
        await FailedRefreshBlocksExistingHostAsync();
        await SectionMessageOmitsLaunchFailureAsync();
        await FailedLaunchRequiresRefreshAsync();
        await AcknowledgedLaunchSurvivesRefreshAsync();
        await DisappearedHostCanReturnAsync();
        await DisposeDuringReloadAsync();
        await DisposeDuringOpenAsync();
        Console.WriteLine("PASS host list initial load, retained refresh, row identity, launch feedback and disposal");
    }

    private static async Task InitialLoadAsync()
    {
        var host = new HostEntry(21, "Available", [123], true, 100);
        var loads = 0;
        var initial = new TaskCompletionSource<HostEntry[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var presenter = new HostListPresenter(() => (++loads) switch
        {
            1 => initial.Task,
            2 => Task.FromCanceled<HostEntry[]>(new CancellationToken(canceled: true)),
            3 => Task.FromResult(Array.Empty<HostEntry>()),
            _ => Task.FromResult(new[] { host })
        }, _ => Task.CompletedTask);

        var loading = presenter.ReloadAsync();
        Require(presenter.State is { Phase: PresentationPhase.Loading, Operation.Kind: HostListOperationKind.InitialLoad },
            "first load publishes pending state");
        initial.SetException(new IOException("catalog unavailable"));
        await loading;
        Require(presenter.State is { Phase: PresentationPhase.Error, Busy: false, Entries.Count: 0 } &&
            presenter.State.Message.Contains("catalog unavailable"), "reload failure permits retry");
        await presenter.ReloadAsync();
        Require(presenter.State is { Phase: PresentationPhase.Cancelled, Busy: false }, "cancelled reload permits retry");
        await presenter.ReloadAsync();
        Require(presenter.State.Phase == PresentationPhase.Empty, "empty inventory");
        await presenter.ReloadAsync();
        Require(presenter.State.Phase == PresentationPhase.Ready, "inventory recovered");
    }

    private static async Task RefreshRetainsRowsAsync()
    {
        var old = new HostEntry(21, "Available", [123], true, 100);
        var current = old with { };
        var blocked = new HostEntry(42, "Unavailable", [], false);
        var loads = 0;
        var opens = 0;
        var reload = new TaskCompletionSource<HostEntry[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var presenter = new HostListPresenter(() => ++loads == 1 ? Task.FromResult(new[] { old }) : reload.Task,
            _ => { opens++; return Task.CompletedTask; });

        await presenter.ReloadAsync();
        var pending = presenter.ReloadAsync();
        Require(presenter.State is { Busy: true, Entries.Count: 1, Operation.Kind: HostListOperationKind.Refresh } &&
            ReferenceEquals(presenter.State.Entries.Single(), old), "refresh retains current entries");
        Require(presenter.ReloadAsync().IsCompletedSuccessfully && presenter.OpenAsync(old).IsCompletedSuccessfully &&
            loads == 2 && opens == 0, "busy presenter rejects duplicate work");
        reload.SetResult([blocked, current]);
        await pending;
        var rows = presenter.State.Rows(current.Identity).ToArray();
        Require(presenter.State.Rows(new HostIdentity(current.Pid, 999)).All(row => !row.Current),
            "matching PID with a different process start is not the local host");
        Require(rows.Length == 2 && rows[0].Current && rows[1].Action == "Unavailable", "current host first");

        // A refresh can produce a value-equal record for the same PID and start time.
        await presenter.OpenAsync(old);
        await presenter.OpenAsync(blocked);
        Require(opens == 0, "old and unavailable rows cannot launch a host");
    }

    private static async Task FailedLaunchRequiresRefreshAsync()
    {
        var entry = new HostEntry(21, "Available", [123], true, 100);
        var another = new HostEntry(70, "Other host", [], true, 700);
        var reload = new TaskCompletionSource<HostEntry[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var retry = new TaskCompletionSource<HostEntry[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var open = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var loads = 0;
        var opens = 0;
        using var presenter = new HostListPresenter(() => (++loads) switch
        {
            1 => Task.FromResult(new[] { entry, another }),
            2 => reload.Task,
            _ => retry.Task
        }, _ => ++opens == 1 ? open.Task : Task.CompletedTask);
        HostListRow Row() => presenter.State.Rows(new HostIdentity(0, null)).First();
        await presenter.ReloadAsync();

        var opening = presenter.OpenAsync(entry);
        Require(Row() is { OpenEnabled: false, PendingAction: "Opening host 21…" }, "opening targets the clicked row");
        await presenter.OpenAsync(entry);
        Require(opens == 1, "a second click during opening cannot launch twice");
        open.SetException(new IOException("host changed"));
        await opening;
        Require(Row() is { Action: "Refresh before retry", OpenEnabled: false, Note: { } note } &&
            note.Contains("host changed") && !presenter.State.Message.Contains("host changed"),
            "launch failure separates section message and target note");
        var rebuilt = presenter.State with { Entries = presenter.State.Entries.ToArray() };
        Require(rebuilt.Rows(new HostIdentity(0, null)).First() == Row(), "rebuild uses the same row state");
        await presenter.OpenAsync(another);
        Require(opens == 1, "uncertain launch result gates every remote launch before refresh");

        var refreshing = presenter.ReloadAsync();
        reload.SetException(new IOException("refresh interrupted"));
        await refreshing;
        Require(presenter.State is { Stale: true, HasRows: true } &&
            presenter.State.Message.Contains("Showing last results") &&
            Row() is { Action: "Refresh to retry", OpenEnabled: false, Note: { } staleNote } &&
            staleNote.Contains("host changed"), "failed refresh shows stale rows and preserves the launch note");
        await presenter.OpenAsync(entry);
        Require(opens == 1, "stale row cannot reopen directly");

        var retrying = presenter.ReloadAsync();
        retry.SetResult([entry, another]);
        await retrying;
        Require(Row() is { Action: "Open host", OpenEnabled: true, Note: null }, "refresh restores availability");
        await presenter.OpenAsync(entry);
        Require(opens == 2 && Row().Action == "Launch requested", "refresh permits retry");
    }

    private static async Task FailedRefreshBlocksExistingHostAsync()
    {
        var host = new HostEntry(21, "Available", [123], true, 100);
        var refresh = new TaskCompletionSource<HostEntry[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var loads = 0;
        var opens = 0;
        using var presenter = new HostListPresenter(() => ++loads == 1 ? Task.FromResult(new[] { host }) : refresh.Task,
            _ => { opens++; return Task.CompletedTask; });
        await presenter.ReloadAsync();
        var pending = presenter.ReloadAsync();
        refresh.SetException(new IOException("refresh interrupted"));
        await pending;
        await presenter.OpenAsync(host);
        var row = presenter.State.Rows(new HostIdentity(0, null)).Single();
        Require(opens == 0 && row is { Action: "Refresh to retry", OpenEnabled: false },
            "a stale inventory alone prevents launching any prior host");
    }

    private static async Task FailedHostRowsKeepTheirOwnActionsAsync()
    {
        var host = new HostEntry(21, "Available", [], true, 100);
        var unavailable = new HostEntry(42, "Unavailable", [], false);
        using var presenter = new HostListPresenter(() => Task.FromResult(new[] { host, unavailable }),
            _ => Task.FromException(new IOException("launch failed")));
        await presenter.ReloadAsync();
        await presenter.OpenAsync(host);
        var rows = presenter.State.Rows(new HostIdentity(0, null)).ToArray();
        var rebuilt = presenter.State with { Entries = presenter.State.Entries.ToArray() };
        Require(rows is [{ Action: "Refresh before retry", OpenEnabled: false }, { Action: "Unavailable", OpenEnabled: false }]
            && rows.SequenceEqual(rebuilt.Rows(new HostIdentity(0, null))),
            "rebuilding the rows after a launch fault retains the appropriate action for each host");
    }

    private static async Task SectionMessageOmitsLaunchFailureAsync()
    {
        const string failure = "host changed between discovery and launch";
        var host = new HostEntry(21, "Available", [], true, 100);
        using var presenter = new HostListPresenter(() => Task.FromResult(new[] { host }),
            _ => Task.FromException(new IOException(failure)));
        await presenter.ReloadAsync();
        await presenter.OpenAsync(host);
        Require(!presenter.State.Message.Contains(failure) && presenter.State.Message.Contains("Refresh"),
            "the section uses generic launch guidance and does not duplicate the target error");
    }

    private static async Task AcknowledgedLaunchSurvivesRefreshAsync()
    {
        var entry = new HostEntry(21, "Available", [123], true, 100);
        var refreshed = entry with { Shells = [778] };
        var entries = new[] { entry };
        var opens = 0;
        using var presenter = new HostListPresenter(() => Task.FromResult(entries),
            _ => { opens++; return Task.CompletedTask; });
        await presenter.ReloadAsync();
        await presenter.OpenAsync(entry);
        entries = [refreshed];
        await presenter.ReloadAsync();
        await presenter.OpenAsync(refreshed);
        Require(opens == 1 && presenter.State.LaunchRequested?.Contains(entry.Identity) == true,
            "an acknowledged launch gates the same identity after refresh");
    }

    private static async Task DisappearedHostCanReturnAsync()
    {
        var entry = new HostEntry(21, "Available", [123], true, 100);
        var reused = entry with { StartUtcTicks = 200 };
        var entries = new[] { entry };
        var opens = new List<HostEntry>();
        using var presenter = new HostListPresenter(() => Task.FromResult(entries),
            host => { opens.Add(host); return Task.CompletedTask; });
        await presenter.ReloadAsync();
        await presenter.OpenAsync(entry);
        entries = [];
        await presenter.ReloadAsync();
        Require(presenter.State.LaunchRequested?.Contains(entry.Identity) == false, "refresh drops vanished identity");
        entries = [reused];
        await presenter.ReloadAsync();
        await presenter.OpenAsync(entry);
        await presenter.OpenAsync(reused);
        Require(opens.SequenceEqual(new[] { entry, reused }), "reused PID launches independently of the old row");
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
        var entry = new HostEntry(33, "Available", [], true, 100);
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
        Require(attempts == 1 && changes == 1 && presenter.State is { Phase: PresentationPhase.Cancelled, Busy: false },
            "late launch completion cannot publish success or launch again after disposal");
    }

    private static void Require(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
    }
}
