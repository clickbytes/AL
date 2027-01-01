using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static AL.Desktop.ProbeSteps;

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
        var root = Path.GetPathRoot(AppContext.BaseDirectory)!;
        var subfolder = new DirectoryInfo(AppContext.BaseDirectory);
        while (subfolder.Parent?.Parent is not null) subfolder = subfolder.Parent;
        if (subfolder.Parent is null) throw new InvalidOperationException("The probe requires a nested application directory.");
        await client.WriteAsync(existing[0].Id, existing[0].Epoch, $"cd /d \"{root}\"\r", token);
        await client.WriteAsync(runner.Id, runner.Epoch, $"cd /d \"{subfolder.FullName}\"\r", token);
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
            new HashSet<string> { savedWindow.ThemeId! }, new WorkspaceOwnerInventory(client.Generation,
                existing.Select(item => item.Id).ToHashSet(), new HashSet<Guid>()));
        await CheckResumedWindowAsync(stored, partial, token, "P3 retry", async window =>
        {
            var missing = Panes(window).Single(view => view.Controller.Current is null);
            await WaitAsync(() => missing.Terminal.IsFocused, "P3 retry starts with keyboard focus", token);
            Require(missing.Header.GetVisualDescendants().OfType<TextBlock>().Any(label =>
                label.Text?.Contains("Interrupted", StringComparison.Ordinal) == true),
                "P3 a missing terminal under the same owner remains interrupted");
            var retry = missing.ContextMenu!.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Retry connection"));
            retry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await WaitAsync(() => Panes(window).Count == 5 && Panes(window).All(view =>
                view.Controller.Current is { CanWrite: false } current && writerById.ContainsKey(current.Id)) &&
                Panes(window).Any(view => view.Terminal.IsFocused && Observes(view, runner)), "P3 retry restores only the missing observer", token);
            RequireResumedLayout(window.CaptureMainWindow(), savedWindow, "P3 after retry");
            return true;
        });
        var selected = await CheckResumedWindowAsync(stored, plans, token, "P3", async window =>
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
            await WaitAsync(() =>
            {
                var views = Panes(window);
                bool InFolder(Guid sessionId, string expected) => views.Any(view =>
                    view.Controller.Current?.Id == sessionId && string.Equals(
                        TerminalFolders.Suggest("cmd", view.Controller.Frame, allowWrap: true), expected,
                        StringComparison.OrdinalIgnoreCase));
                return InFolder(existing[0].Id, root) && InFolder(runner.Id, subfolder.FullName);
            }, "P3 restored screens retain their distinct shell working directories", token);
            var saved = await window.SaveMainSnapshotAsync(WorkspaceSnapshotKind.Named, "P3 after resume");
            Require(saved.Id is not null, saved.Message);
            var captured = store.Load(workspace.Id, saved.Id!.Value) ?? throw new InvalidDataException("P3 resumed snapshot is missing.");
            RequireResumedLayout(captured.Windows.Single(), savedWindow, "P3 saved after resume");

            var after = await client.ListAsync(token);
            Require(after.Select(session => (session.Id, session.ProcessId, session.Epoch, session.CanWrite)).ToHashSet()
                .SetEquals(before.Select(session => (session.Id, session.ProcessId, session.Epoch, session.CanWrite))),
                "P3 resumes without launching or transferring write access");
            // A background save must not displace the clean workspace the user closes last.
            store.Save(captured with { Info = captured.Info with { Id = Guid.NewGuid(), WorkspaceId = Guid.NewGuid(),
                CreatedUtc = DateTimeOffset.UtcNow } });
            return captured;
        });
        Require(store.LastSavedWorkspace() != workspace.Id && TerminalWindow.StartupEnabled,
            "another workspace saved later, default startup enabled");
        await CheckStartupAsync(selected, token, runner);
        Require(before.Select(s => (s.Id, s.ProcessId, s.Epoch, s.CanWrite)).ToHashSet().SetEquals(
            (await client.ListAsync(token)).Select(s => (s.Id, s.ProcessId, s.Epoch, s.CanWrite))),
            "startup preserves live terminal identity and writer epochs");
        await client.DetachAsync(runner.Id, token);
        await CheckStartupAsync(selected, token, runner, free: true);
        var released = await client.AttachAsync(runner.Id, token);
        Require((await client.ClaimAsync(runner.Id, released.Epoch, token)).CanWrite,
            "Closing the restored view releases the writer");
        return selected;
    }

    private static async Task<Guid> CheckChangedOwnerAsync(WorkspaceSnapshot snapshot, string path, CancellationToken token)
    {
        await using var replacement = await SessionClient.OpenAsync(token);
        WorkspaceStorage.Open().Save(snapshot);
        var savedWindow = snapshot.Windows.Single();
        Require((await replacement.ListAsync(token)).Length == 0 &&
            savedWindow.Tabs.SelectMany(tab => tab.Root.EnumeratePanes())
                .All(pane => pane.Session is { } link && link.OwnerGeneration != replacement.Generation),
            "P4 replacement owner starts empty and has a fresh generation");
        var obsolete = savedWindow.Tabs.SelectMany(tab => tab.Root.EnumeratePanes())
            .Select(pane => pane.Session!).ToArray();
        var stale = WorkspaceRestorePlanner.PlanAttachments(snapshot, new HashSet<string> { "cmd" },
            new HashSet<string> { savedWindow.ThemeId! }, new WorkspaceOwnerInventory(obsolete[0].OwnerGeneration,
                obsolete.Select(link => link.SessionId).ToHashSet(), new HashSet<Guid>()));
        Require(stale.Groups.Count == 4, "P4 stale plan starts with four supposedly live terminals");
        await CheckResumedWindowAsync(snapshot, stale, token, "P4 stale plan", async window =>
        {
            await WaitAsync(() => Panes(window).Count == 5 && Panes(window).All(IsOwnerChangedPlaceholder),
                "P4 owner change during attachment preserves the five placeholders", token);
            RequireResumedLayout(window.CaptureMainWindow(), savedWindow, "P4 stale plan");
            Require((await replacement.ListAsync(token)).Length == 0, "P4 stale attachments never start a profile");
            return true;
        });
        var plans = await TerminalWindow.GetResumePlansAsync(snapshot, token);
        Require(plans.Groups.Count == 0 && plans.Panes.Count == 5 &&
            plans.Panes.All(pane => pane is { Status: WorkspaceRestoreStatus.OwnerChanged, LiveAttachment: null, ProfileId: "cmd" }),
            "P4 fresh inventory plans five placeholders for a different host");
        await CheckResumedWindowAsync(snapshot, plans, token, "P4", async window =>
        {
            await WaitAsync(() =>
            {
                var views = Panes(window);
                return views.Count == 5 && views.All(IsOwnerChangedPlaceholder);
            }, "P4 five visible placeholders explain the host change", token);
            RequireResumedLayout(window.CaptureMainWindow(), savedWindow, "P4 resumed layout");
            await window.OpenSessionRecoveryAsync();
            await WaitAsync(() => window.GetVisualDescendants().OfType<TextBlock>().Any(label =>
                label.Name == "RecoveryStateText" && label.IsEffectivelyVisible &&
                label.Text == "All 4 terminals have ended."), "DS4 counts distinct earlier terminals", token);
            Require(Named<Button>(window, "StartEndedTerminals").IsEffectivelyEnabled, "DS4 offers to start them");
            PreviewProbe.Capture(window, Path.ChangeExtension(path, "recovery.png"));
            Click(Named<Button>(window, "HomeReturnToTerminal"));
            await CheckToolReviewAsync(window, token);
            Require((await replacement.ListAsync(token)).Length == 0, "P4 resume starts no shell");
            return true;
        });
        await CheckStartupAsync(snapshot, token);
        await CheckHomeStartupAsync(snapshot, token);
        Require((await replacement.ListAsync(token)).Length == 0, "P4 replacement remains empty after cleanup");
        await CheckColdSshPaneAsync(snapshot, obsolete[0], replacement, token);

        Exception? launchFailure = null;
        try
        {
            await CheckResumedWindowAsync(snapshot, plans, token, "P4 explicit start", async window =>
            {
                await WaitAsync(() =>
                {
                    var views = Panes(window);
                    return views.Count == 5 && views.All(IsOwnerChangedPlaceholder) &&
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
                    return views.Count == 5 && views.Count(IsOwnerChangedPlaceholder) == 4 &&
                        views.Any(pane => pane.Terminal.CanWrite && pane.Controller.Current is { Exited: false, CanWrite: true, Shell: "cmd" } &&
                            pane.Controller.Frame is { } frame && frame.Runs.Any(run => run.Text.Contains('>')));
                }, "P4 starts one writable cmd while four panes stay ended", token);
                var observer = Panes(window).Single(pane => pane.Controller.Current is not null);
                var started = await replacement.ListAsync(token);
                Require(started.Length == 1 && started[0] is { ProcessId: > 0, Shell: "cmd", Exited: false, CanWrite: false } &&
                    started[0].Id == observer.Controller.Current!.Id &&
                    started[0].ProcessId == observer.Controller.Current.ProcessId &&
                    observer.Controller.Generation == replacement.Generation && observer.Terminal.CanWrite,
                    "P4 explicit start creates exactly one new cmd PID and grants the pane input");
                var captured = window.CaptureMainWindow() ?? throw new InvalidDataException("P4 started layout is missing.");
                var active = savedWindow.Tabs.Single(tab => tab.Id == savedWindow.ActiveTabId).ActivePaneId;
                var capturedPanes = captured.Tabs.SelectMany(tab => tab.Root.EnumeratePanes());
                Require(capturedPanes.Single(pane => pane.Id == active).Session == new WorkspaceSessionLink(replacement.Generation, started[0].Id) &&
                    capturedPanes.Count(pane => pane.Session?.OwnerGeneration == replacement.Generation) == 1 &&
                    !HasSavedRunnerMarker(observer.Controller.Frame!),
                    "P4 starts only the focused pane and does not replay the saved runner command");
                return true;
            });
            await CheckScreenProfileRecoveryAsync(snapshot, replacement, token);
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
        return replacement.Generation;
    }

    private static async Task CheckScreenProfileRecoveryAsync(WorkspaceSnapshot snapshot, SessionClient replacement,
        CancellationToken token)
    {
        // Resume claims an unowned terminal. Keep its writer on a different client
        // so this scenario still verifies that screen recovery preserves an observer.
        var live = (await replacement.ListAsync(token)).Single();
        var attached = await replacement.AttachAsync(live.Id, token);
        var existing = attached.CanWrite ? attached : await replacement.TakeAsync(live.Id, attached.Epoch, token);
        Require(existing.CanWrite && existing.ProcessId == live.ProcessId, "P4 another client holds the live terminal");
        var savedWindow = snapshot.Windows.Single();
        var screen = savedWindow.Tabs.Single(tab => tab.Id == savedWindow.ActiveTabId);
        var selected = screen.Root.EnumeratePanes().ToArray();
        var runner = selected.Single(pane => pane.Id == screen.ActivePaneId);
        var logs = selected.Single(pane => pane.Id != screen.ActivePaneId);
        var observing = runner with { Session = new WorkspaceSessionLink(replacement.Generation, existing.Id) };
        var replacementScreen = screen with
        {
            Root = new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Vertical, 50,
                new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Horizontal, 50, observing, logs),
                new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Horizontal, 50,
                    runner with { Id = Guid.NewGuid() }, logs with { Id = Guid.NewGuid() }))
        };
        var updated = snapshot with
        {
            Windows = [savedWindow with { Tabs = savedWindow.Tabs.Select(tab => tab.Id == screen.Id ? replacementScreen : tab).ToArray() }]
        };
        var plans = await TerminalWindow.GetResumePlansAsync(updated, token);
        await CheckResumedWindowAsync(updated, plans, token, "P4 screen profiles", async window =>
        {
            await WaitAsync(() => Panes(window).Count == 7 && Panes(window).Any(pane => Observes(pane, existing)),
                "P4 screen recovery starts with one existing observer and six placeholders", token);
            var existingPane = Panes(window).Single(pane => Observes(pane, existing));
            var layout = existingPane.GetVisualAncestors().OfType<WorkspaceLayoutView>().First();
            var missing = Panes(window).First(pane => pane.GetVisualAncestors().Contains(layout) &&
                IsOwnerChangedPlaceholder(pane) && pane.ContextMenu is not null);
            var action = missing.ContextMenu!.Items.OfType<MenuItem>()
                .Single(item => Equals(item.Header, "Start the ended terminals on this screen…"));

            async Task<Control> OpenConfirmationAsync()
            {
                action.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await WaitAsync(() => ProbeDialog(window, "Start 2 new terminals?") is not null,
                    "P4 screen recovery asks for confirmation", token);
                return ProbeDialog(window, "Start 2 new terminals?")!;
            }

            var recoveryPath = Path.Combine(Path.GetTempPath(), "AL-workspace-tests",
                Guid.Parse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE")!).ToString("N"), "AL recovery DS5");
            Directory.CreateDirectory(recoveryPath);
            var edit = window.EditRecoverySettingsAsync();
            await WaitAsync(() => ProbeDialog(window, "Folder and tool after a restart") is not null,
                "DS5 recovery settings", token);
            var settings = ProbeDialog(window, "Folder and tool after a restart")!;
            Named<TextBox>(settings, "RecoveryFolder").Text = recoveryPath;
            Click(FindButton(settings, "Save settings"));
            await edit;
            Require(SessionRecoveryProfile.Read(window.Workspace.Id).Folder == recoveryPath,
                "DS5 approved folder persisted");
            var confirmation = await OpenConfirmationAsync();
            Require(confirmation.GetVisualDescendants().OfType<TextBlock>().Any(label =>
                    label.Text is { } message && message.Contains(recoveryPath, StringComparison.Ordinal) &&
                    message.Contains("duplicate", StringComparison.Ordinal)),
                "P4 names the two unique new terminals and explains the duplicate");
            Click(FindButton(confirmation, "Cancel"));
            Require((await replacement.ListAsync(token)).Length == 1, "P4 screen recovery cancellation creates no terminal");

            Click(FindButton(await OpenConfirmationAsync(), "Start terminals"));
            await WaitAsync(() => Panes(window).Count(pane => pane.Controller.Current is { Exited: false, CanWrite: true }) == 2 &&
                window.Notices.History.Any(notice => notice.Text.Contains("Started 2 of 2", StringComparison.Ordinal)),
                "P4 confirmed screen recovery creates two writable terminals", token);
            var after = await replacement.ListAsync(token);
            var started = after.Where(session => session.Id != existing.Id).ToArray();
            Require(after.Single(session => session.Id == existing.Id) == existing && Panes(window).Contains(existingPane) &&
                started.Length == 2 && started.All(session => session is { Exited: false, CanWrite: false, Shell: "cmd" }) &&
                Panes(window).Where(pane => pane.Controller.Current?.Id != existing.Id && pane.Controller.Frame is not null)
                    .All(pane => !HasSavedRunnerMarker(pane.Controller.Frame!)),
                "P4 preserves the existing observer and starts each new saved profile without replay");
            var captured = window.CaptureMainWindow() ?? throw new InvalidDataException("P4 screen recovery layout is missing.");
            Require(captured.Tabs.Single(tab => tab.Id != screen.Id) == savedWindow.Tabs.Single(tab => tab.Id != screen.Id) &&
                captured.Tabs.Single(tab => tab.Id == screen.Id).Root.EnumeratePanes()
                    .Count(pane => pane.Session?.OwnerGeneration == replacement.Generation) == 3,
                "P4 only changes bindings on the selected screen and leaves the duplicate alone");
            await WaitAsync(() => Panes(window).Count(p => p.Controller.Current is { } current &&
                current.Id != existing.Id && p.Controller.Frame is { } frame &&
                string.Concat(frame.Runs.OrderBy(r => r.Row).ThenBy(r => r.Column).Select(r => r.Text))
                    .Contains("DS5>", StringComparison.OrdinalIgnoreCase)) == 2,
                "DS5 two native cmd prompts in the approved folder with spaces", token);
            var duplicate = existingPane.GetVisualAncestors().OfType<WorkspaceLayoutView>().First()
                .GetVisualDescendants().OfType<WorkspacePaneView>().Single(IsOwnerChangedPlaceholder);
            duplicate.ContextMenu!.Items.OfType<MenuItem>()
                .Single(item => Equals(item.Header, "Start the ended terminals on this screen…"))
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Require((await replacement.ListAsync(token)).Length == 3 && AlDialogHost.For(window).Surface is null,
                "P4 a second screen recovery does not offer to restart the remaining duplicate");
            return true;
        });
    }

    private static bool IsOwnerChangedPlaceholder(WorkspacePaneView pane) =>
        pane.IsEffectivelyVisible && !pane.Terminal.CanWrite && pane.Controller.Current is null &&
        pane.Header.GetVisualDescendants().OfType<TextBlock>().Any(label =>
            label.Text == WorkspaceStyle.RestoreOwnerChangedLabel &&
            Equals(ToolTip.GetTip(label), WorkspaceStyle.RestoreOwnerChangedDetail));

    private static async Task CheckColdSshPaneAsync(WorkspaceSnapshot original, WorkspaceSessionLink previous,
        SessionClient host, CancellationToken token)
    {
        var pane = new WorkspacePaneSnapshot(Guid.NewGuid(), WindowRestorePlanner.NormalizeProfile("ssh"), Session: previous,
            ConnectionProfileId: Guid.NewGuid(), ConnectionDestination: "recovery-probe.invalid");
        var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), pane.Id, pane);
        var window = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Normal,
            TerminalTheme.Carbon.Name, tab.Id, [tab]);
        var snapshot = original with { Info = original.Info with { WorkspaceId = Guid.NewGuid(), Id = Guid.NewGuid() }, Windows = [window] };
        var plan = await TerminalWindow.GetResumePlansAsync(snapshot, token);
        await CheckResumedWindowAsync(snapshot, plan, token, "cold SSH", async restored =>
        {
            var view = Panes(restored).Single();
            var reconnect = Named<Button>(view, "EndedReconnect");
            Require(reconnect.IsEffectivelyVisible && reconnect.IsEnabled, "SSH recovery action is visible on the pane");
            Require((await host.ListAsync(token)).Length == 0, "cold restore does not start SSH");
            Click(reconnect);
            await WaitAsync(() => restored.Notices.History.Any(notice => notice.Text.Contains("unavailable", StringComparison.OrdinalIgnoreCase)),
                "deleted SSH profile reports how to recover", token);
            Require((await host.ListAsync(token)).Length == 0, "missing profile cannot launch another destination");
            return true;
        });
    }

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
