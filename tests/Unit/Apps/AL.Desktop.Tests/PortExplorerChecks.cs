using System.Net;
using AL.Checks;
using AL.Desktop;
using AL.Session.Contracts;

/// <summary>The list of local ports and the watch of one, without a window and without the ports of this computer.</summary>
internal static class PortExplorerChecks
{
    private static readonly LocalListener Web = new(IPAddress.Loopback, 5173, 900);
    private static readonly LocalListener Foreign = new(IPAddress.Parse("192.168.1.5"), 445, 4);

    internal static async Task RunAsync()
    {
        await ListsOwnersAsync();
        await GoesToTheTerminalAsync();
        await RejectsChangedOwnerAsync();
        await DisablingRetiresReadsAsync(fail: false);
        await DisablingRetiresReadsAsync(fail: true);
        await SaysNothingAfterTheTargetChangedAsync();
        await RefusesWhenTheTableFailsAsync();
        await WatchEndsWithTheChangeAsync();
        await WatchWaitsForAPortAsync();
        await ClosingAfterReenableAsync();
        await WatchStopsQuietlyAsync();
    }

    private static async Task ListsOwnersAsync()
    {
        await using var rig = new Rig();
        await rig.Ports.ShowAsync();
        Same(["  445", " 5173", "Refresh"], rig.Picker.Choices.Select(choice => choice.Title[..Math.Min(5, choice.Title.Length)]
            .Replace("Refre", "Refresh")), "rows in the order of the table");
        Check(rig.Picker.Choices[1].Detail.EndsWith("PID 800", StringComparison.Ordinal) &&
            !rig.Picker.Choices[0].Detail.Contains("PID", StringComparison.Ordinal), "only a process of AL names a terminal");
        Check(rig.Activity is { Running: 0, Begun.Count: 1 }, "the activity ends with the reading");

        await rig.Picker.Choices[0].Run();
        Same(["Process details", "Copy endpoint", "Watch port"], rig.Picker.Choices.Select(choice => choice.Title),
            "a foreign address offers neither a browser nor a terminal");

        await rig.Ports.ShowAsync(8080);
        Check(rig.Picker.Choices[0].Title == "Watch port 8080" && rig.Picker.Initial == "8080", "a free port can be awaited");
    }

    private static async Task GoesToTheTerminalAsync()
    {
        await using var rig = new Rig();
        await rig.Ports.ShowAsync();
        await rig.Picker.Choices[1].Run();
        var actions = rig.Picker.Choices;
        await rig.Picker.ChooseAsync("Go to terminal");
        Same([rig.Session.Id], rig.Navigator.Shown, "the terminal of the listener is shown");

        rig.Host.Sessions = [rig.Session with { StartedUtcTicks = 2 }];
        await actions.Single(choice => choice.Title == "Go to terminal").Run();
        Check(rig.Navigator.Shown.Count == 1 && rig.Notices.Texts[^1] == CommandAvailability.Outdated,
            "a terminal with the same number that started later is another one");
    }

    private static async Task RejectsChangedOwnerAsync()
    {
        var row = Web;
        await using var rig = new Rig(ids => [new(row, "server", ids.Single())]);
        await rig.Ports.ShowAsync();
        await rig.Picker.Choices.Single(choice => choice.Title.Contains("server")).Run();
        row = Web with { Pid = 901 };
        await rig.Picker.ChooseAsync("Go to terminal");
        Check(rig.Navigator.Shown.Count == 0 && rig.Notices.Texts.Single() == CommandAvailability.Outdated,
            "a different process now owns this endpoint even though the same terminal survives");
    }

    private static async Task DisablingRetiresReadsAsync(bool fail)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var proceed = new ManualResetEventSlim();
        await using var rig = new Rig(_ =>
        {
            started.SetResult();
            if (!proceed.Wait(CheckLimits.Hang)) throw new TimeoutException("Read stayed blocked.");
            if (fail) throw new IOException("Obsolete read.");
            return [];
        });
        var reading = rig.Ports.ShowAsync();
        try
        {
            await started.Task.WaitAsync(CheckLimits.Hang);
            rig.Ports.SetEnabled(false);
            rig.Ports.SetEnabled(true);
        }
        finally { proceed.Set(); }
        await reading;
        Check(rig.Picker.Title is null && rig.Notices.Texts.Count == 0 && rig.Activity.Running == 0,
            "a late read or error cannot reopen a disabled and re-enabled tool");
    }

    private static async Task SaysNothingAfterTheTargetChangedAsync()
    {
        await using var rig = new Rig();
        rig.Active.Current = false;
        await rig.Ports.ShowAsync();
        Check(rig.Picker.Title is null && rig.Notices.Texts.Count == 0, "nothing opens over another terminal");
    }

    private static async Task RefusesWhenTheTableFailsAsync()
    {
        await using var rig = new Rig(_ => throw new IOException("No table."));
        await rig.Ports.ShowAsync();
        Check(rig.Picker.Title is null && rig.Notices.Texts is ["No table."] &&
            rig.Notices.LastSeverity == NoticeSeverity.Warning && rig.Activity.Running == 0, "a failed reading says why");
    }

    private static async Task WatchEndsWithTheChangeAsync()
    {
        LocalListener[] table = [Web, Foreign];
        await using var watch = new WatchRig(() => table);
        watch.Watch.Start(5173, Web);
        Check(watch.Watch.Port == 5173 && watch.Notices.Texts is ["Watching TCP port 5173."], "the start is said");
        await watch.ReadAsync(2);
        Check(watch.Watch.Port == 5173, "an unchanged listener goes on");
        table = [Web with { Pid = 901 }, Foreign];
        await watch.EndAsync();
        Check(watch.Notices.Texts[^1] == "TCP port 5173 changed.", "another owner is a change");
        await watch.Notices.LastAction!.Run();
        Same([5173], watch.Shown, "the notice shows the port");
    }

    private static async Task WatchWaitsForAPortAsync()
    {
        LocalListener[] table = [Foreign];
        await using var watch = new WatchRig(() => table);
        watch.Watch.Start(5173, null);
        await watch.ReadAsync(2);
        table = [Foreign, Web];
        await watch.EndAsync();
        Check(watch.Notices.Texts.Count == 2, "the opened port is said once");
        var oldAction = watch.Notices.LastAction!;
        watch.Watch.Stop();
        await oldAction.Run();
        Check(watch.Shown.Count == 0, "a retired notice cannot reopen Port Explorer");
    }

    private static async Task ClosingAfterReenableAsync()
    {
        await using var rig = new Rig();
        await rig.Ports.ShowAsync();
        await rig.Picker.Choices[1].Run();
        var go = rig.Picker.Choices.Single(choice => choice.Title == "Go to terminal");
        await rig.Picker.ChooseAsync("Watch port");
        Check(rig.Ports.Watch.Port == Web.Port, "listening port selected");
        rig.Ports.SetEnabled(false);
        Check(rig.Ports.Watch.Port is null, "disabling stopped the active listener watch");
        rig.Ports.SetEnabled(true);
        await go.Run();
        Check(rig.Navigator.Shown.Count == 0, "a previously offered jump expired on disable");
        await rig.Ports.ShowAsync(Web.Port);
        Check(!rig.Picker.Choices.Any(row => row.Title.StartsWith("Stop watching", StringComparison.Ordinal)),
            "no lingering stop action after enabling");
        await rig.Picker.Choices[1].Run();
        await rig.Picker.ChooseAsync("Go to terminal");
        Same([rig.Session.Id], rig.Navigator.Shown, "only the fresh navigation succeeded");

        await using var watch = new WatchRig(() => [Foreign]);
        watch.Watch.Start(Web.Port, Web);
        await watch.EndAsync();
        Same(["Watching TCP port 5173.", "TCP port 5173 changed."], watch.Notices.Texts,
            "closing the listener reports one change");
    }

    private static async Task WatchStopsQuietlyAsync()
    {
        await using var watch = new WatchRig(() => [Web]);
        watch.Watch.Start(5173, Web);
        var stopFirst = watch.Notices.LastAction!;
        watch.Watch.Start(445, Foreign);
        await stopFirst.Run();
        Check(watch.Watch.Port == 445, "the notice of an earlier watch does not stop a later one");
        var changes = watch.Changes;
        watch.Watch.Dispose();
        Check(watch.Watch.Port is null && watch.Changes == changes && watch.Notices.Texts.Count == 2,
            "the end of the window says nothing");
    }

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Ports: " + what);
    }

    private static void Same<T>(IEnumerable<T> expected, IEnumerable<T> actual, string what) =>
        Check(expected.SequenceEqual(actual), $"{what}: {string.Join(" | ", actual)}");

    private sealed class Rig : IAsyncDisposable
    {
        internal Rig(Func<HashSet<int>, PortOwner[]>? read = null)
        {
            Host.Sessions = [Session];
            Active = new(Host);
            Ports = new(Picker, Notices, Activity, Active, Navigator, Host,
                read ?? (ids => [new(Foreign, "System", null), new(Web, "node", ids.Single())]));
        }

        internal SessionInfo Session { get; } = new(Guid.NewGuid(), "pwsh", 800, 1, 1, true, false);
        internal SessionController Host { get; } = new();
        internal StandInPicker Picker { get; } = new();
        internal StandInNotices Notices { get; } = new();
        internal StandInActivity Activity { get; } = new();
        internal StandInNavigator Navigator { get; } = new();
        internal StandInActivePane Active { get; }
        internal PortExplorer Ports { get; }

        public async ValueTask DisposeAsync()
        {
            Ports.Dispose();
            await Host.DisposeAsync();
        }
    }

    private sealed class WatchRig : IAsyncDisposable
    {
        private readonly SemaphoreSlim reads = new(0);
        private readonly TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal WatchRig(Func<LocalListener[]> table)
        {
            Watch = new(Notices, () => { var rows = table(); reads.Release(); return rows; },
                port => { Shown.Add(port); return Task.CompletedTask; }, TimeSpan.FromMilliseconds(5));
            Watch.Changed += () => { Changes++; if (Watch.Port is null) ended.TrySetResult(); };
        }

        internal StandInNotices Notices { get; } = new();
        internal List<int> Shown { get; } = [];
        internal int Changes { get; private set; }
        internal PortWatch Watch { get; }

        internal async Task ReadAsync(int times)
        {
            while (times-- > 0)
                if (!await reads.WaitAsync(CheckLimits.Hang)) throw new TimeoutException("The port was not read.");
        }

        /// <summary>The watch ends, and then says why.</summary>
        internal async Task EndAsync()
        {
            await ended.Task.WaitAsync(CheckLimits.Hang);
            if (!SpinWait.SpinUntil(() => Notices.Texts.Count > 1, CheckLimits.Hang))
                throw new TimeoutException("The change was not said.");
        }

        public ValueTask DisposeAsync()
        {
            Watch.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
