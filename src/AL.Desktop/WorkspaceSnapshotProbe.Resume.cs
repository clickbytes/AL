using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal static partial class WorkspaceSnapshotProbe
{
    private const string SavedRunnerMarker = "AL-P4-SAVED-RUNNER-INPUT";

    private static async Task<WorkspaceSnapshot> CheckFullResumeAsync(SessionClient client, CancellationToken token)
    {
        var existing = await client.ListAsync(token);
        Require(existing.Length == 3 && existing.All(session => session is { CanWrite: true, Exited: false, Shell: "cmd" }),
            "P3 starts with three existing cmd writers");
        var runner = await client.CreateAsync("cmd", 96, 25, token);
        await client.WriteAsync(runner.Id, runner.Epoch, $"echo {SavedRunnerMarker}\r", token);
        var before = await client.ListAsync(token);
        Require(before.Length == 4 && before.All(session => session is { CanWrite: true, Exited: false, Shell: "cmd" }),
            "P3 fixture contains four live terminals");

        WorkspacePaneSnapshot Pane(Guid sessionId) =>
            new(Guid.NewGuid(), "cmd", "workspace-root", 15, new(client.Generation, sessionId));
        var editor = Pane(existing[0].Id);
        var build = Pane(existing[1].Id);
        var logs = Pane(existing[2].Id);
        var testRunner = Pane(runner.Id);
        var logsObserver = Pane(existing[2].Id);
        var code = new WorkspaceTabSnapshot(Guid.NewGuid(), editor.Id,
            new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Vertical, 55, editor,
                new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Horizontal, 65, build, logs)));
        var tests = new WorkspaceTabSnapshot(Guid.NewGuid(), testRunner.Id,
            new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Vertical, 70, testRunner, logsObserver));
        var savedWindow = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Normal, TerminalTheme.Carbon.Name,
            tests.Id, [code, tests], new WorkspaceScreenSplit(WorkspaceSplitAxis.Horizontal, 60,
                new WorkspaceScreenLeaf(code.Id), new WorkspaceScreenLeaf(tests.Id)));
        var workspace = WorkspaceContext.Create();
        var snapshot = new WorkspaceSnapshot(new(Guid.NewGuid(), workspace.Id, DateTimeOffset.UtcNow, "P3 full workspace",
            WorkspaceSnapshotKind.Named, WorkspaceSnapshot.CurrentSchemaVersion), [savedWindow]);
        var store = WorkspaceStorage.Open();
        store.Save(snapshot);
        var stored = store.Load(workspace.Id, snapshot.Info.Id) ?? throw new InvalidDataException("P3 saved workspace is missing.");
        RequireResumedLayout(stored.Windows.Single(), savedWindow, "P3 persisted fixture");

        var plans = await TerminalWindow.GetResumePlansAsync(stored, token);
        Require(plans.Panes.Count == 5 && plans.Groups.Count == 4 &&
            plans.Groups.Single(group => group.Link == logs.Session).PaneIds.SequenceEqual([logs.Id, logsObserver.Id]),
            "P3 fresh inventory plans five observations of four terminals");
        var writerById = before.ToDictionary(session => session.Id);
        var partial = WorkspaceRestorePlanner.PlanAttachments(stored, new HashSet<string> { "cmd" },
            new HashSet<string> { savedWindow.ThemeId }, new WorkspaceOwnerInventory(client.Generation,
                existing.Select(item => item.Id).ToHashSet(), new HashSet<Guid>()));
        await CheckResumedWindowAsync(stored, partial, token, "P3 retry", async window =>
        {
            var missing = Panes(window).Single(view => view.Controller.Current is null);
            await WaitAsync(() => missing.Terminal.IsFocused, "P3 retry starts with keyboard focus", token);
            var retry = missing.ContextMenu!.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Retry connection"));
            retry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await WaitAsync(() => Panes(window).Count == 5 && Panes(window).All(view =>
                view.Controller.Current is { CanWrite: false } current && writerById.ContainsKey(current.Id)) &&
                Panes(window).Any(view => view.Terminal.IsFocused && Observes(view, runner)), "P3 retry restores only the missing observer", token);
            RequireResumedLayout(window.CaptureMainWindow(), savedWindow, "P3 after retry");
            return true;
        });
        return await CheckResumedWindowAsync(stored, plans, token, "P3", async window =>
        {
            await WaitAsync(() =>
            {
                var views = Panes(window);
                return views.Count == 5 && views.All(pane => pane.IsEffectivelyVisible &&
                    pane.Controller.Current is { } current && writerById.TryGetValue(current.Id, out var writer) &&
                    pane.Controller.Generation == client.Generation && Observes(pane, writer)) &&
                    views.Count(pane => pane.Controller.Current?.Id == logs.Session!.SessionId) == 2 &&
                    views.Any(pane => pane.Controller.Current?.Id == runner.Id && pane.Terminal.IsFocused &&
                        pane.Controller.Frame is { } frame && HasSavedRunnerMarker(frame));
            }, "P3 five visible observers, with the original PIDs and runner focus", token);
            RequireResumedLayout(window.CaptureMainWindow(), savedWindow, "P3 resumed layout");
            var saved = await window.SaveMainSnapshotAsync(WorkspaceSnapshotKind.Named, "P3 after resume");
            Require(saved.Id is not null, saved.Message);
            var captured = store.Load(workspace.Id, saved.Id!.Value) ?? throw new InvalidDataException("P3 resumed snapshot is missing.");
            RequireResumedLayout(captured.Windows.Single(), savedWindow, "P3 saved after resume");

            var after = await client.ListAsync(token);
            Require(after.Select(session => (session.Id, session.ProcessId, session.Epoch, session.CanWrite)).ToHashSet()
                .SetEquals(before.Select(session => (session.Id, session.ProcessId, session.Epoch, session.CanWrite))),
                "P3 resumes without launching or transferring write access");
            return captured;
        });
    }

    private static async Task CheckLostWorkspaceAsync(WorkspaceSnapshot snapshot, CancellationToken token)
    {
        await using var replacement = await SessionClient.OpenAsync(token);
        var savedWindow = snapshot.Windows.Single();
        Require((await replacement.ListAsync(token)).Length == 0 &&
            savedWindow.Tabs.SelectMany(tab => PaneWorkspaceSnapshotMapper.EnumeratePanes(tab.Root))
                .All(pane => pane.Session is { } link && link.OwnerGeneration != replacement.Generation),
            "P4 replacement owner starts empty and has a fresh generation");
        var obsolete = savedWindow.Tabs.SelectMany(tab => PaneWorkspaceSnapshotMapper.EnumeratePanes(tab.Root))
            .Select(pane => pane.Session!).ToArray();
        var stale = WorkspaceRestorePlanner.PlanAttachments(snapshot, new HashSet<string> { "cmd" },
            new HashSet<string> { savedWindow.ThemeId }, new WorkspaceOwnerInventory(obsolete[0].OwnerGeneration,
                obsolete.Select(link => link.SessionId).ToHashSet(), new HashSet<Guid>()));
        Require(stale.Groups.Count == 4, "P4 stale plan starts with four supposedly live terminals");
        await CheckResumedWindowAsync(snapshot, stale, token, "P4 stale plan", async window =>
        {
            await WaitAsync(() => Panes(window).Count == 5 && Panes(window).All(IsInterruptedPlaceholder),
                "P4 owner loss during attachment preserves the five placeholders", token);
            RequireResumedLayout(window.CaptureMainWindow(), savedWindow, "P4 stale plan");
            Require((await replacement.ListAsync(token)).Length == 0, "P4 stale attachments never start a profile");
            return true;
        });
        var plans = await TerminalWindow.GetResumePlansAsync(snapshot, token);
        Require(plans.Groups.Count == 0 && plans.Panes.Count == 5 &&
            plans.Panes.All(pane => pane is { Status: WorkspaceRestoreStatus.Interrupted, LiveAttachment: null, ProfileId: "cmd" }),
            "P4 fresh inventory plans five interrupted placeholders");
        await CheckResumedWindowAsync(snapshot, plans, token, "P4", async window =>
        {
            await WaitAsync(() =>
            {
                var views = Panes(window);
                return views.Count == 5 && views.All(IsInterruptedPlaceholder);
            }, "P4 five visible interrupted placeholders", token);
            RequireResumedLayout(window.CaptureMainWindow(), savedWindow, "P4 resumed layout");
            Require((await replacement.ListAsync(token)).Length == 0, "P4 resume starts no shell");
            return true;
        });
        Require((await replacement.ListAsync(token)).Length == 0, "P4 replacement remains empty after cleanup");

        Exception? launchFailure = null;
        try
        {
            await CheckResumedWindowAsync(snapshot, plans, token, "P4 explicit start", async window =>
            {
                await WaitAsync(() =>
                {
                    var views = Panes(window);
                    return views.Count == 5 && views.All(IsInterruptedPlaceholder) &&
                        views.Count(pane => pane.Terminal.IsFocused) == 1;
                }, "P4 selected saved pane is ready for an explicit start", token);
                var target = Panes(window).Single(pane => pane.Terminal.IsFocused);
                var action = target.ContextMenu!.Items.OfType<MenuItem>()
                    .Single(item => Equals(item.Header, "Start saved profile"));
                Require(action.IsEnabled && (await replacement.ListAsync(token)).Length == 0,
                    "P4 explicit start requires a user action on the saved pane");
                action.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

                await WaitAsync(() =>
                {
                    var views = Panes(window);
                    return views.Count == 5 && views.Count(IsInterruptedPlaceholder) == 4 &&
                        views.Any(pane => pane.Controller.Current is { Exited: false, CanWrite: false, Shell: "cmd" } &&
                            pane.Controller.Frame is { } frame && frame.Runs.Any(run => run.Text.Contains('>')));
                }, "P4 starts one observed cmd while four panes remain interrupted", token);
                var observer = Panes(window).Single(pane => pane.Controller.Current is not null);
                var started = await replacement.ListAsync(token);
                Require(started.Length == 1 && started[0] is { ProcessId: > 0, Shell: "cmd", Exited: false, CanWrite: false } &&
                    started[0].Id == observer.Controller.Current!.Id &&
                    started[0].ProcessId == observer.Controller.Current.ProcessId &&
                    observer.Controller.Generation == replacement.Generation && !observer.Terminal.CanWrite,
                    "P4 explicit start creates exactly one new cmd PID and keeps the pane an observer");
                var captured = window.CaptureMainWindow() ?? throw new InvalidDataException("P4 started layout is missing.");
                var active = savedWindow.Tabs.Single(tab => tab.Id == savedWindow.ActiveTabId).ActivePaneId;
                var capturedPanes = captured.Tabs.SelectMany(tab => PaneWorkspaceSnapshotMapper.EnumeratePanes(tab.Root));
                Require(capturedPanes.Single(pane => pane.Id == active).Session == new WorkspaceSessionLink(replacement.Generation, started[0].Id) &&
                    capturedPanes.Count(pane => pane.Session?.OwnerGeneration == replacement.Generation) == 1 &&
                    !HasSavedRunnerMarker(observer.Controller.Frame!),
                    "P4 starts only the focused pane and does not replay the saved runner command");
                return true;
            });
        }
        catch (Exception failure)
        {
            launchFailure = failure;
            throw;
        }
        finally
        {
            try { await CleanupAsync(replacement); }
            catch (Exception failure) when (launchFailure is not null) { Console.Error.WriteLine(failure); }
        }
    }

    private static bool IsInterruptedPlaceholder(WorkspacePaneView pane) =>
        pane.IsEffectivelyVisible && !pane.Terminal.CanWrite && pane.Controller.Current is null &&
        pane.Header.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == "Saved layout") &&
        pane.Header.GetVisualDescendants().OfType<TextBlock>().Any(label =>
            label.Text?.Contains("Interrupted", StringComparison.Ordinal) == true);

    private static bool HasSavedRunnerMarker(TerminalFrame frame) =>
        frame.Runs.GroupBy(run => run.Row).Any(row =>
            string.Concat(row.OrderBy(run => run.Column).Select(run => run.Text)).Trim() == SavedRunnerMarker);

    private static async Task<T> CheckResumedWindowAsync<T>(WorkspaceSnapshot snapshot, WorkspaceAttachPlan plans,
        CancellationToken token, string checkpoint, Func<TerminalWindow, Task<T>> check)
    {
        var windows = await WorkspaceRestoreCoordinator.OpenAsync(new WorkspaceContext(snapshot.Info.WorkspaceId),
            new WorkspaceRestoreSelection(snapshot, null), plans.Panes, () => token.IsCancellationRequested, resume: true);
        Exception? primaryFailure = null;
        try
        {
            Require(windows.Count == 1 && windows[0].Workspace.Id == snapshot.Info.WorkspaceId,
                $"{checkpoint} opens one window in the saved workspace");
            return await check(windows[0]);
        }
        catch (Exception failure)
        {
            primaryFailure = failure;
            throw;
        }
        finally
        {
            var failures = new List<Exception>();
            foreach (var window in windows)
            {
                try { await CloseAsync(window, $"{checkpoint} restore cleanup"); }
                catch (Exception failure) { failures.Add(failure); }
            }
            if (failures.Count != 0 && primaryFailure is null) throw new AggregateException($"{checkpoint} restore cleanup failed.", failures);
            foreach (var failure in failures) Console.Error.WriteLine(failure);
        }
    }

    private static void RequireResumedLayout(WorkspaceWindowSnapshot? actual, WorkspaceWindowSnapshot expected, string checkpoint)
    {
        Require(actual is not null && actual.Id == expected.Id && actual.Mode == expected.Mode &&
            actual.ThemeId == expected.ThemeId && actual.ActiveTabId == expected.ActiveTabId &&
            actual.ScreenLayout == expected.ScreenLayout && actual.Tabs.SequenceEqual(expected.Tabs),
            $"{checkpoint} preserves screen and pane IDs, ratios, profiles and focus");
    }
}
