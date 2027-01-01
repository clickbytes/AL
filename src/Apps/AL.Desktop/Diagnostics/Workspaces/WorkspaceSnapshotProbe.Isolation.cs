using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using static AL.Desktop.ProbeSteps;

namespace AL.Desktop;

internal static partial class WorkspaceSnapshotProbe
{
    private static async Task CheckWorkspaceIsolationAsync(SessionClient client, SessionInfo first, SessionInfo second,
        CancellationToken token)
    {
        var third = await client.CreateAsync("cmd", 96, 25, token);
        var a = WorkspaceContext.Create();
        var b = WorkspaceContext.Create();
        var catalog = WorkspaceStorage.Catalog();
        catalog.Create(a.Id, "A");
        catalog.Create(b.Id, "B");
        var windows = new List<Window>();
        Exception? primaryFailure = null;
        try
        {
            var primary = await OpenAsync(a, first);
            var p1 = await primary.SaveMainSnapshotAsync(WorkspaceSnapshotKind.Named, "Single");
            var store = WorkspaceStorage.Open();
            Require(p1.Id is Guid single && ContainsOnly(store.Load(a.Id, single), first.Id), "P1 single process binding");

            var secondary = await OpenAsync(a, second);
            var other = await OpenAsync(b, third);

            var same = primary.SaveMainSnapshotAsync(WorkspaceSnapshotKind.Named, "A only");
            var foreign = other.SaveMainSnapshotAsync(WorkspaceSnapshotKind.Named, "B only");
            var resultA = await same;
            var resultB = await foreign;
            var aId = resultA.Id ?? throw new InvalidOperationException(resultA.Message);
            var bId = resultB.Id ?? throw new InvalidOperationException(resultB.Message);
            Require(ContainsOnly(store.Load(a.Id, aId), first.Id, second.Id) &&
                ContainsOnly(store.Load(b.Id, bId), third.Id), "P2 exact per-workspace window and terminal sets");
            Require(store.Load(a.Id, bId) is null && store.Load(b.Id, aId) is null &&
                store.List(a.Id).All(entry => entry.WorkspaceId == a.Id && entry.Id != bId) &&
                store.List(b.Id).All(entry => entry.WorkspaceId == b.Id && entry.Id != aId),
                "P2 scoped history and load");
            var reverse = a.Capture(secondary, WorkspaceSnapshotKind.Automatic, null)!;
            await a.SaveAsync(reverse);
            Require(ContainsOnly(store.Load(a.Id, reverse.Info.Id), first.Id, second.Id),
                "P2 save from the second window includes same-workspace primary only");
            // Keep the source pane open. Each restored window uses separate inventory and pane clients.
            // Close the other original views before adding four simultaneous observer copies.
            await CloseAsync(primary, "P2 original A");
            windows.Remove(primary);
            await CloseAsync(other, "P2 original B");
            windows.Remove(other);
            var selected = new WorkspaceRestoreSelection(store.Load(a.Id, aId)!, null);
            foreach (var round in new[] { 1, 2 })
            {
                var restored = await RestoreAsync(secondary, selected);
                windows.AddRange(restored);
                Require(restored.Count == 2 && restored.All(window => window.Workspace.Id == a.Id),
                    "P2 entire layout from an open window of the session");
                await WaitAsync(() => restored.SelectMany(Panes).Any(p => Observes(p, first)) &&
                    restored.SelectMany(Panes).Any(p => Observes(p, second)), $"P2 reopened observers, round {round}", token);
                var captured = a.Capture(secondary, WorkspaceSnapshotKind.Named, $"Reopened {round}")!;
                await a.SaveAsync(captured);
                Require(store.Load(a.Id, captured.Info.Id)?.Windows.Length == 1 + 2 * round,
                    "P2 repeated restore keeps unique window, screen and pane IDs");
            }
            // Exercise the real host connection ceiling separately from the normal regression.
            if (Environment.GetEnvironmentVariable("AL_PROBE_CONNECTION_PRESSURE") == "1")
            {
                // Four existing windows and the probe use nine client pairs. The first restore
                // uses two more. The second can open inventory, then its pane hits the ceiling.
                var retired = windows[^1];
                await CloseAsync(retired, "P2 pressure setup");
                windows.Remove(retired);
                var before = a.Capture(secondary, WorkspaceSnapshotKind.Automatic, null)!;
                try
                {
                    var extra = await RestoreAsync(secondary, selected);
                    windows.AddRange(extra);
                    throw new InvalidDataException("Expected the isolated host to refuse additional connections.");
                }
                catch (InvalidOperationException failure) when (
                    failure.Message.StartsWith("Cannot attach to the saved terminal.", StringComparison.Ordinal))
                {
                    var after = a.Capture(secondary, WorkspaceSnapshotKind.Automatic, null)!;
                    Require(before.Windows.Select(w => w.Id).ToHashSet().SetEquals(after.Windows.Select(w => w.Id)),
                        "a failed connection keeps the original windows");
                }

                // Hold three new pairs simultaneously to prove both attempted windows released
                // their inventory and pane capacity before the restore returned.
                await using var firstSlot = await SessionClient.OpenAsync(token);
                await using var secondSlot = await SessionClient.OpenAsync(token);
                await using var thirdSlot = await SessionClient.OpenAsync(token);
                Require(firstSlot.Generation == client.Generation && secondSlot.Generation == client.Generation &&
                    thirdSlot.Generation == client.Generation, "P2 restore rollback releases all host slots");
            }
            var live = await client.ListAsync(token);
            Require(live.Length == 3 && live.All(session => session.CanWrite) &&
                live.Select(session => session.Id).ToHashSet().SetEquals([first.Id, second.Id, third.Id]),
                "P2 no process creation or takeover during capture");
        }
        catch (Exception failure)
        {
            primaryFailure = failure;
            throw;
        }
        finally
        {
            var failures = new List<Exception>();
            foreach (var window in windows.AsEnumerable().Reverse())
            {
                try { await CloseAsync(window, "P2 window cleanup"); }
                catch (Exception failure) { failures.Add(failure); }
            }
            if (failures.Count != 0)
            {
                if (primaryFailure is null) throw new AggregateException("P2 window cleanup failed.", failures);
                foreach (var failure in failures)
                    Console.Error.WriteLine(failure);
            }
        }

        Task<IReadOnlyList<TerminalWindow>> RestoreAsync(TerminalWindow from, WorkspaceRestoreSelection chosen) =>
            WorkspaceRestoreCoordinator.OpenAsync(a, chosen,
                WindowRestorePlanner.Plan(chosen.Snapshot, chosen.PaneId, from.Controller), () => false);

        bool ContainsOnly(WorkspaceSnapshot? saved, params Guid[] expected) =>
            saved is not null && saved.Windows.Length == expected.Length &&
            saved.Windows.All(w => w.Tabs.Length == 1 && w.Tabs[0].Root is WorkspacePaneSnapshot) &&
            saved.Windows.Select(w => ((WorkspacePaneSnapshot)w.Tabs[0].Root).Session).ToHashSet()
                .SetEquals(expected.Select(id => new WorkspaceSessionLink(client.Generation, id)));

        async Task<TerminalWindow> OpenAsync(WorkspaceContext context, SessionInfo session)
        {
            var pane = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd", Session: new(client.Generation, session.Id));
            var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), pane.Id, pane);
            var saved = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Normal,
                TerminalTheme.Carbon.Name, tab.Id, [tab]);
            var planned = new WorkspacePaneRestore(pane.Id, "cmd", WorkspaceRestoreStatus.AttachAvailable, pane.Session);
            var window = await TerminalWindow.OpenRestoredMainWindowAsync(saved, [planned], context);
            windows.Add(window);
            await WaitAsync(() => Panes(window).Count == 1 && Observes(Panes(window)[0], session),
                "P2 main observer connected", token);
            return window;
        }
    }
}
