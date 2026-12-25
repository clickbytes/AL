using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal static partial class WorkspaceSnapshotProbe
{
    private const string SnapshotName = "P4 isolated layout";

    internal static Window Window(IClassicDesktopStyleApplicationLifetime lifetime, string path)
    {
        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var owner = new Window { Width = 260, Height = 120, ShowInTaskbar = false, ShowActivated = false };
        var exitCode = 1;
        owner.Closed += (_, _) => lifetime.Shutdown(exitCode);
        owner.Opened += async (_, _) =>
        {
            string report;
            try
            {
                report = await RunAsync(path);
                exitCode = 0;
            }
            catch (Exception failure) { report = $"FAIL {failure}"; }
            try
            {
                using var output = new StreamWriter(new FileStream(path, FileMode.CreateNew));
                await output.WriteLineAsync(report);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { exitCode = 1; }
            finally { owner.Close(); }
        };
        return owner;
    }

    private static async Task<string> RunAsync(string path)
    {
        var previous = Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE");
        Require(Guid.TryParse(previous, out var guard) && guard != Guid.Empty &&
            File.Exists(Path.Combine(AppContext.BaseDirectory, "AL.SessionProbe.exe")) &&
            File.Exists(Path.Combine(AppContext.BaseDirectory, "TerminalFixture.exe")), "isolated lab bundle");
        var original = Guid.NewGuid();
        var replacement = Guid.NewGuid();
        // Ends a probe that hangs. On a busy computer a good run takes several times as long as on a free one.
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(150));
        try
        {
            SetInstance(original);
            var token = budget.Token;
            await using var originalClient = await SessionClient.OpenAsync(token);
            var owner = originalClient.Generation;
            int first, second;
            Guid fresh;
            try
            {
                WorkspaceSnapshot snapshot, full;
                (snapshot, first, second, full) = await CheckLiveOwnerAsync(originalClient, token);
                var previousTerminals = LiveTerminalIdentities(await originalClient.ListAsync(token));
                Require(previousTerminals.Count == 4, "P4 previous host still has the four saved terminals");
                SetInstance(replacement);
                await CheckChangedOwnerAsync(full, path, token);
                fresh = await CheckReplacementOwnerAsync(snapshot, owner, token);
                Require(previousTerminals.SetEquals(LiveTerminalIdentities(await originalClient.ListAsync(token))),
                    "P4 restore and explicit start preserve the previous host's original live PIDs and writer epochs");
            }
            finally { await CleanupAsync(originalClient); }
            await CheckNewSessionAsync(path, budget.Token);
            await CheckSessionTabsAsync(path, budget.Token);
            await CheckExplorerAsync(path, budget.Token);
            return $"PASS named=true automatic=true observer=true selected=true " +
                $"live_pids={first},{second} owner={owner} replacement={fresh} " +
                $"pressure={Environment.GetEnvironmentVariable("AL_PROBE_CONNECTION_PRESSURE") == "1"} " +
                "owner_loss_layout_only=true explicit_profile=true main_window=true resume=1/2/5/4 lost_owner=1/2/5/0 catalog_resume=true p1_single=true p1_new_session=true explorer_screens=8 session_tab_activation=true last_screen_cancel_save=true flush_close=true resume_after_history=true p4_start=1/5 observer_retry=true stale_owner=true p2_workspace_isolation=2/3/3/3 repeated_multiwindow_restore=2 host_changed=true previous_owner_intact=true approved_folder=true screen_restart=2 opt_in_archive=true tool_cancel=true default_resume=true show_home_start=true last_workspace=true live_focus=true occupied_observer=true free_writer_input=true footer=true folder_capture=true clean=true";
        }
        finally
        {
            Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", previous);
            RemoveStore(original);
            RemoveStore(replacement);
        }
    }

    private static HashSet<(Guid Id, int ProcessId, long Epoch, bool CanWrite)> LiveTerminalIdentities(SessionInfo[] sessions) =>
        sessions.Where(session => !session.Exited)
            .Select(session => (session.Id, session.ProcessId, session.Epoch, session.CanWrite)).ToHashSet();

    private static async Task<(WorkspaceSnapshot Snapshot, int First, int Second, WorkspaceSnapshot Full)> CheckLiveOwnerAsync(
        SessionClient client, CancellationToken token)
    {
        Require((await client.ListAsync(token)).Length == 0, "original owner starts empty");
        PaneWorkspaceWindow? workspace = null;
        var theme = TerminalTheme.All.Single(item => item.Name == "Midnight");
        try
        {
            var first = await client.CreateAsync("cmd", 96, 25, token);
            var second = await client.CreateAsync("cmd", 96, 25, token);
            workspace = new PaneWorkspaceWindow(first.Id, theme);
            var workspaceId = workspace.Workspace.Id;
            workspace.Show();
            await WaitAsync(() => Panes(workspace).Count == 1 && Observes(Panes(workspace)[0], first) &&
                FindButton(workspace, "Save layout").IsEffectivelyEnabled, "open first pane", token);
            var selector = workspace.GetVisualDescendants().OfType<ComboBox>().Single();
            selector.SelectedItem = selector.Items.Cast<object>().Single(item =>
                item.ToString()?.EndsWith($" · {second.ProcessId}", StringComparison.Ordinal) == true);
            Click(FindButton(workspace, "Split right"));
            await WaitAsync(() => Panes(workspace).Count == 2 && Panes(workspace).Any(p => Observes(p, second)) &&
                FindButton(workspace, "Save layout").IsEffectivelyEnabled, "open second pane", token);

            Click(FindButton(workspace, "Save layout"));
            Control? nameDialog = null;
            await WaitAsync(() => (nameDialog = ProbeDialog(workspace, "Save layout")) is not null, "open layout name dialog", token);
            Named<TextBox>(nameDialog!, "WorkspaceSnapshotName").Text = SnapshotName;
            var save = Named<Button>(nameDialog!, "SaveWorkspaceSnapshot");
            await WaitAsync(() => save.IsEnabled, "validate layout name", token);
            Click(save);
            await WaitAsync(() => ProbeDialog(workspace, "Save layout") is null && FindButton(workspace, "Save layout").IsEffectivelyEnabled,
                "complete named save", token);
            await CloseAsync(workspace);
            workspace = null;

            var store = WorkspaceStorage.Open();
            var entries = store.List(workspaceId);
            var info = entries.Single(entry => entry.Kind == WorkspaceSnapshotKind.Named && entry.Name == SnapshotName);
            Require(entries.Any(entry => entry.Kind == WorkspaceSnapshotKind.Automatic && store.Load(entry.Id) is not null),
                "automatic SQLite snapshot");
            var snapshot = store.Load(info.Id) ?? throw new InvalidOperationException("Could not load named snapshot.");
            var saved = snapshot.Windows.Single();
            var tab = saved.Tabs.Single();
            Require(saved.ThemeId == theme.Name && tab.Root is WorkspaceSplitSnapshot
            {
                Axis: WorkspaceSplitAxis.Horizontal,
                First: WorkspacePaneSnapshot left,
                Second: WorkspacePaneSnapshot right
            } && left.Session == new WorkspaceSessionLink(client.Generation, first.Id) &&
                right.Session == new WorkspaceSessionLink(client.Generation, second.Id) && tab.ActivePaneId == right.Id,
                "SQLite topology, theme, active pane and session identities");

            workspace = PaneWorkspaceWindow.OpenRestored(snapshot);
            await WaitAsync(() => Panes(workspace).Count == 2 && Panes(workspace).Any(p => Observes(p, first)) &&
                Panes(workspace).Any(p => Observes(p, second)) && FindButton(workspace, "Save layout").IsEffectivelyEnabled,
                "restore both observers on the same shell PIDs", token);
            Require(Panes(workspace).All(p => p.Terminal.ColorTheme == theme), "restored theme");
            await CloseAsync(workspace);
            workspace = PaneWorkspaceWindow.OpenRestored(snapshot, tab.ActivePaneId);
            await WaitAsync(() => Panes(workspace).Count == 1 && Observes(Panes(workspace)[0], second) &&
                FindButton(workspace, "Save layout").IsEffectivelyEnabled, "restore selected pane only", token);
            await CheckMainWindowAsync(snapshot, client.Generation, first, second, token);
            var live = await client.ListAsync(token);
            Require(live.Select(s => s.Id).ToHashSet().SetEquals([first.Id, second.Id]) && live.All(s => s.CanWrite),
                "restore starts no extra shells and preserves current writer");
            await CloseAsync(workspace);
            workspace = null;
            await CheckWorkspaceIsolationAsync(client, first, second, token);
            await CheckCatalogAsync(client, token);
            var full = await CheckFullResumeAsync(client, token);
            return (snapshot, first.ProcessId, second.ProcessId, full);
        }
        finally
        {
            if (workspace is not null) await CloseAsync(workspace);
        }
    }

    private static async Task CheckMainWindowAsync(WorkspaceSnapshot snapshot, Guid generation,
        SessionInfo first, SessionInfo second, CancellationToken token)
    {
        var saved = snapshot.Windows.Single();
        var originalTab = saved.Tabs.Single();
        var savedPane = originalTab.Root.EnumeratePanes().Last();
        var single = savedPane with { Id = Guid.NewGuid() };
        saved = saved with { Tabs = [originalTab, new WorkspaceTabSnapshot(Guid.NewGuid(), single.Id, single)] };
        var candidate = snapshot with { Windows = [saved] };
        var plans = WorkspaceRestorePlanner.Plan(candidate, new HashSet<string> { "cmd" },
            new HashSet<string> { saved.ThemeId! }, new WorkspaceOwnerInventory(generation,
                new HashSet<Guid> { first.Id, second.Id }, new HashSet<Guid>()));
        var window = await TerminalWindow.OpenRestoredMainWindowAsync(saved, plans, new WorkspaceContext(snapshot.Info.WorkspaceId));
        try
        {
            await WaitAsync(() => Panes(window).Count == 2 && Panes(window).Any(p => Observes(p, first)) &&
                Panes(window).Any(p => Observes(p, second)), "main window restores both live terminal PIDs", token);
            var captured = window.CaptureMainWindow() ?? throw new InvalidOperationException("Main workspace not captured.");
            Require(captured.Tabs.Length == 2 && captured.Tabs[0].Root is WorkspaceSplitSnapshot &&
                captured.ActiveTabId == captured.Tabs[0].Id && captured.ThemeId == saved.ThemeId,
                "main window captures tabs, split, active tab and theme");
            var info = snapshot.Info with { Id = Guid.NewGuid(), Name = "G2 main workspace" };
            var store = WorkspaceStorage.Open();
            store.Save(new WorkspaceSnapshot(info, [captured]));
            Require(store.Load(info.Id)?.Windows.Single().Tabs.Length == 2, "main window capture roundtrips through SQLite");
        }
        finally { await CloseAsync(window); }
    }

    private static async Task<Guid> CheckReplacementOwnerAsync(WorkspaceSnapshot snapshot, Guid owner,
        CancellationToken token)
    {
        await using var client = await SessionClient.OpenAsync(token);
        Require(client.Generation != owner && (await client.ListAsync(token)).Length == 0, "new owner starts empty");
        var workspace = PaneWorkspaceWindow.OpenRestored(snapshot);
        try
        {
            await WaitAsync(() => Panes(workspace).Count == 2 && FindButton(workspace, "Start saved profile").IsEffectivelyEnabled,
                "restore layout from a different host", token);
            Require(Panes(workspace).All(p => IsOwnerChangedPlaceholder(p) &&
                p.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == "cmd")) &&
                (await client.ListAsync(token)).Length == 0, "owner change restores layout without shells");
            Click(FindButton(workspace, "Start saved profile"));
            await WaitAsync(() => Panes(workspace).Count == 2 &&
                Panes(workspace)[1].Controller.Current is { Shell: "cmd", CanWrite: false } &&
                Panes(workspace)[0].Controller.Current is null && FindButton(workspace, "Start saved profile").IsEffectivelyEnabled,
                "explicit start binds only the previously selected pane", token);
            var started = await client.ListAsync(token);
            Require(started.Length == 1 && started[0].Id == Panes(workspace)[1].Controller.Current!.Id,
                "one saved profile explicitly started");
            return client.Generation;
        }
        finally
        {
            await CloseAsync(workspace);
            await CleanupAsync(client);
        }
    }

    private static bool Observes(WorkspacePaneView pane, SessionInfo expected) =>
        pane.Controller.Current is { CanWrite: false } current && current.Id == expected.Id &&
        current.ProcessId == expected.ProcessId && pane.Controller.Frame is not null;

    private static List<WorkspacePaneView> Panes(Window window) =>
        window.GetVisualDescendants().OfType<WorkspacePaneView>().ToList();

    private static Control? ProbeDialog(Window window, string title)
    {
        var host = AlDialogHost.For(window);
        return host.Title == title ? host.Surface : null;
    }

    private static Button FindButton(Control window, string label) =>
        window.GetVisualDescendants().OfType<Button>().Single(button => WorkspaceButtonStyle.GetCaption(button.Content) == label);

    private static T Named<T>(Control window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().SingleOrDefault(control => control.Name == name)
        ?? throw new InvalidOperationException($"Missing {typeof(T).Name} {name} in {window.GetType().Name}.");

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static async Task CloseAsync(Window window, string checkpoint = "snapshot cleanup")
    {
        if (!window.IsVisible) return;
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Complete(object? sender, EventArgs args) => closed.TrySetResult();
        window.Closed += Complete;
        try
        {
            window.Close();
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(60));
        }
        catch (TimeoutException failure)
        {
            throw new TimeoutException($"{checkpoint}: {window.GetType().Name} did not close.", failure);
        }
        finally { window.Closed -= Complete; }
    }

    private static async Task CleanupAsync(SessionClient client)
    {
        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var token = cleanup.Token;
        foreach (var session in await client.ListAsync(token))
        {
            var attached = await client.AttachAsync(session.Id, token);
            var writer = attached.CanWrite ? attached : await client.TakeAsync(attached.Id, attached.Epoch, token);
            await client.CloseAsync(writer.Id, writer.Epoch, token);
        }
        Require((await client.ListAsync(token)).Length == 0, "test shells cleaned up");
    }

    private static async Task WaitAsync(Func<bool> ready, string checkpoint, CancellationToken token)
    {
        try { while (!ready()) await Task.Delay(25, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw new TimeoutException(checkpoint); }
    }

    private static void Require(bool condition, string checkpoint)
    {
        if (!condition) throw new InvalidOperationException(checkpoint);
    }

    private static void SetInstance(Guid instance) =>
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", instance.ToString("N"));

    private static void RemoveStore(Guid instance)
    {
        var folder = Path.Combine(Path.GetTempPath(), "AL-workspace-tests", instance.ToString("N"));
        if (!Directory.Exists(folder)) return;
        foreach (var file in new[] { "workspaces.db", "workspaces.db-journal", "workspaces.db-wal", "workspaces.db-shm" })
            File.Delete(Path.Combine(folder, file));
        var recovery = Path.Combine(folder, "AL recovery DS5");
        if (Directory.Exists(recovery)) Directory.Delete(recovery);
        var archive = Path.Combine(folder, "Archives");
        if (Directory.Exists(archive))
        {
            File.Delete(Path.Combine(archive, "archive.lock"));
            Directory.Delete(archive);
        }
        var suggestions = Path.Combine(folder, "Folders");
        if (Directory.Exists(suggestions))
        {
            foreach (var file in Directory.EnumerateFiles(suggestions, "*.al-history"))
                if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out _)) File.Delete(file);
            File.Delete(Path.Combine(suggestions, "archive.lock"));
            Directory.Delete(suggestions);
        }
        File.Delete(Path.Combine(folder, "start-empty"));
        File.Delete(Path.Combine(folder, "last-workspace"));
        File.Delete(Path.Combine(folder, "last-workspace.lock"));
        Directory.Delete(folder);
    }
}
