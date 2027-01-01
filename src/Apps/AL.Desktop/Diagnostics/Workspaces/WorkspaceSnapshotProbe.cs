using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using static AL.Desktop.ProbeSteps;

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
                WorkspaceSnapshot full;
                (first, second, full) = await CheckLiveOwnerAsync(originalClient, token);
                var previousTerminals = LiveTerminalIdentities(await originalClient.ListAsync(token));
                Require(previousTerminals.Count == 4, "P4 previous host still has the four saved terminals");
                SetInstance(replacement);
                fresh = await CheckChangedOwnerAsync(full, path, token);
                Require(previousTerminals.SetEquals(LiveTerminalIdentities(await originalClient.ListAsync(token))),
                    "P4 restore and explicit start preserve the previous host's original live PIDs and writer epochs");
            }
            finally { await CleanupAsync(originalClient); }
            await CheckNewSessionAsync(path, budget.Token);
            await CheckSessionTabsAsync(path, budget.Token);
            await CheckExplorerAsync(path, budget.Token);
            var windowReport = await TerminalWindowProbe.RunAsync(path, previous!);
            return $"PASS named=true automatic=true observer=true selected=true " +
                $"live_pids={first},{second} owner={owner} replacement={fresh} " +
                $"pressure={Environment.GetEnvironmentVariable("AL_PROBE_CONNECTION_PRESSURE") == "1"} " +
                "owner_loss_layout_only=true explicit_profile=true main_window=true resume=1/2/5/4 lost_owner=1/2/5/0 catalog_resume=true p1_single=true p1_new_session=true explorer_screens=8 session_tab_activation=true last_screen_cancel_save=true flush_close=true resume_after_history=true p4_start=1/5 observer_retry=true stale_owner=true p2_workspace_isolation=2/3/3/3 repeated_multiwindow_restore=2 host_changed=true previous_owner_intact=true approved_folder=true screen_restart=2 opt_in_archive=true tool_cancel=true default_resume=true show_home_start=true last_workspace=true live_focus=true occupied_observer=true free_writer_input=true footer=true folder_capture=true clean=true " +
                windowReport;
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

    private static async Task<(int First, int Second, WorkspaceSnapshot Full)> CheckLiveOwnerAsync(
        SessionClient client, CancellationToken token)
    {
        Require((await client.ListAsync(token)).Length == 0, "original owner starts empty");
        TerminalWindow? window = null;
        var theme = TerminalTheme.All.Single(item => item.Name == "Midnight");
        try
        {
            var first = await client.CreateAsync("cmd", 96, 25, token);
            var second = await client.CreateAsync("cmd", 96, 25, token);
            var workspace = WorkspaceContext.Create();
            window = await OpenSplitAsync(client.Generation, workspace, theme, first, second, token);
            await SaveLayoutByNameAsync(window, token);
            // A change after the named save is what the automatic save records.
            await FocusAsync(Panes(window).Single(p => Observes(p, first)), token);
            await FocusAsync(Panes(window).Single(p => Observes(p, second)), token);
            await CloseAsync(window);
            window = null;

            var store = WorkspaceStorage.Open();
            var entries = store.List(workspace.Id);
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

            IReadOnlyList<WorkspacePaneRestore> Plan(Guid? pane) => WorkspaceRestorePlanner.Plan(snapshot,
                new HashSet<string> { "cmd" }, new HashSet<string> { theme.Name }, new WorkspaceOwnerInventory(
                    client.Generation, new HashSet<Guid> { first.Id, second.Id }, new HashSet<Guid>()), pane);
            window = await TerminalWindow.OpenRestoredMainWindowAsync(saved, Plan(null), workspace);
            await WaitAsync(() => Panes(window).Count == 2 && Panes(window).Any(p => Observes(p, first)) &&
                Panes(window).Any(p => Observes(p, second)), "restore both observers on the same shell PIDs", token);
            Require(Panes(window).All(p => p.Terminal.ColorTheme == theme), "restored theme");
            await CloseAsync(window);
            window = null;
            window = (await WorkspaceRestoreCoordinator.OpenAsync(workspace, new(snapshot, tab.ActivePaneId),
                Plan(tab.ActivePaneId), () => false)).Single();
            await WaitAsync(() => Panes(window).Count == 1 && Observes(Panes(window)[0], second),
                "restore selected pane only", token);
            await CheckMainWindowAsync(snapshot, client.Generation, first, second, token);
            var live = await client.ListAsync(token);
            Require(live.Select(s => s.Id).ToHashSet().SetEquals([first.Id, second.Id]) && live.All(s => s.CanWrite),
                "restore starts no extra shells and preserves current writer");
            await CloseAsync(window);
            window = null;
            await CheckWorkspaceIsolationAsync(client, first, second, token);
            await CheckCatalogAsync(client, token);
            var full = await CheckFullResumeAsync(client, token);
            return (first.ProcessId, second.ProcessId, full);
        }
        finally
        {
            if (window is not null) await CloseAsync(window);
        }
    }

    private static async Task SaveLayoutByNameAsync(TerminalWindow window, CancellationToken token)
    {
        await PaletteAsync(window, "Save layout…", token);
        Control? dialog = null;
        await WaitAsync(() => (dialog = ProbeDialog(window, "Save layout")) is not null, "open layout name dialog", token);
        Named<TextBox>(dialog!, "WorkspaceSnapshotName").Text = SnapshotName;
        var save = Named<Button>(dialog!, "SaveWorkspaceSnapshot");
        await WaitAsync(() => save.IsEnabled, "validate layout name", token);
        Click(save);
        await WaitAsync(() => ProbeDialog(window, "Save layout") is null &&
            window.Notices.History.Any(notice => notice.Text == $"Saved layout “{SnapshotName}”."),
            "complete named save", token);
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
