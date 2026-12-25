using System.Diagnostics;
using System.Reflection;
using AL.Agents;
using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class RecoveryAccountChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run(Action<Window, double> setScaling)
    {
        var file = AgentProfileLocation.Resolve();
        if (!file.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The recovery account test requires an isolated profile file.");
        var root = Directory.CreateTempSubdirectory("al-recovery-accounts-");
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new Avalonia.Threading.AvaloniaSynchronizationContext());
        var window = new TerminalWindow(true) { Width = 740, Height = 580 };
        var store = new AgentProfileStore(file);
        var passed = false;
        try
        {
            var work = store.Attach("Work", "claude", Directory.CreateDirectory(Path.Combine(root.FullName, "work")).FullName);
            var personal = store.Attach("Personal", "claude", Directory.CreateDirectory(Path.Combine(root.FullName, "personal")).FullName);
            window.Show();
            VisualConsistencyChecks.Flush(window);
            CheckSettings(window, work, root.FullName, setScaling);
            CheckDialogs(window, personal, setScaling);
            CheckPaneMenu(window, work);
            CheckEndedTerminals(work);
            CheckPaneWorkspaceWindow(work);
            passed = true;
        }
        finally
        {
            AlDialogHost.For(window).Cancel();
            window.Close();
            foreach (var profile in store.List()) store.Remove(profile);
            SynchronizationContext.SetSynchronizationContext(previous);
            if (passed) root.Delete(recursive: true);
            else Console.WriteLine($"Recovery account test files kept: {root.FullName}");
        }
        Console.WriteLine("PASS account choice in recovery settings, account and open-conversation dialogs, pane actions");
        Console.WriteLine("PASS saved layouts keep the account after exit, lost connection and replaced host");
    }

    private static void CheckSettings(TerminalWindow window, AgentProfile work, string folder, Action<Window, double> setScaling)
    {
        var host = AlDialogHost.For(window);
        var edit = window.EditRecoverySettingsAsync();
        Wait(window, () => host.IsOpen);
        var tool = Find<ComboBox>(host, "RecoveryTool");
        var account = Find<ComboBox>(host, "RecoveryAccount");
        if (account.IsVisible) throw new InvalidOperationException("Shells have no account.");
        tool.SelectedIndex = 3;
        if (account.IsVisible) throw new InvalidOperationException("SSH has no account.");
        tool.SelectedIndex = 1;
        VisualConsistencyChecks.Flush(window);
        if (!account.IsVisible || account.ItemCount != 1 ||
            !Find<TextBlock>(host, "RecoveryAccountHint").Text!.StartsWith("No Codex account", StringComparison.Ordinal))
            throw new InvalidOperationException("A tool without accounts must say so.");
        Capture(window, setScaling, "settings-no-account");
        tool.SelectedIndex = 2;
        if (account.ItemCount != 3) throw new InvalidOperationException("Expected the two Claude Code accounts.");
        account.SelectedIndex = 1;
        Find<TextBox>(host, "RecoveryFolder").Text = folder;
        VisualConsistencyChecks.ExpectMainAction(host.Surface!, "recovery settings");
        VisualConsistencyChecks.ExpectFieldSizes(host.Surface!, "recovery settings");
        if (!Find<TextBlock>(host, "RecoveryAccountLabel").IsEffectivelyVisible)
            throw new InvalidOperationException("The account list needs a visible label.");
        Capture(window, setScaling, "settings-account");
        host.Surface!.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Save settings"))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Wait(window, () => edit.IsCompleted);
        edit.GetAwaiter().GetResult();

        edit = window.EditRecoverySettingsAsync();
        Wait(window, () => host.IsOpen);
        if ((Find<ComboBox>(host, "RecoveryAccount").SelectedItem?.ToString()) != work.Name)
            throw new InvalidOperationException("The saved account is not selected.");
        host.Cancel();
        Wait(window, () => edit.IsCompleted);
    }

    private static void CheckDialogs(TerminalWindow window, AgentProfile personal, Action<Window, double> setScaling)
    {
        var host = AlDialogHost.For(window);
        var choose = (Task)Invoke(window, "ChooseRecoveryAccountAsync", "claude", new AgentProfileStore(AgentProfileLocation.Resolve()).List())!;
        Wait(window, () => host.IsOpen);
        var accounts = Find<ComboBox>(host, "ResumeAccount");
        var resume = Find<Button>(host, "ResumeOnAccount");
        if (resume.IsEnabled || accounts.SelectedItem is not null)
            throw new InvalidOperationException("No account may be preselected.");
        accounts.SelectedIndex = 1;
        if (!resume.IsEnabled || accounts.SelectedItem?.ToString() != personal.Name)
            throw new InvalidOperationException("Choosing an account must enable resume.");
        VisualConsistencyChecks.ExpectMainAction(host.Surface!, "choose account");
        VisualConsistencyChecks.ExpectFieldSizes(host.Surface!, "choose account");
        Capture(window, setScaling, "choose-account");
        host.Cancel();
        Wait(window, () => choose.IsCompleted);

        foreach (var shown in new[] { true, false })
        {
            var ask = (Task)Invoke(window, "AskAboutOpenConversationAsync", shown)!;
            Wait(window, () => host.IsOpen);
            if (Find<Button>(host, "GoToConversationPane").IsVisible != shown)
                throw new InvalidOperationException("Only a shown conversation can be focused.");
            VisualConsistencyChecks.ExpectMainAction(host.Surface!, "open conversation");
            Capture(window, setScaling, shown ? "open-conversation" : "hidden-conversation");
            host.Cancel();
            Wait(window, () => ask.IsCompleted);
        }
    }

    private static void CheckPaneMenu(TerminalWindow window, AgentProfile work)
    {
        foreach (var (shell, account) in new (string, Guid?)[] { ("generic", work.Id), ("cmd", work.Id), ("generic", null) })
        {
            var id = Guid.NewGuid();
            var view = new WorkspacePaneView(new WorkspacePane(id, null), _ => { }, TerminalTheme.Carbon)
                { ContextMenu = new ContextMenu() };
            Invoke(window, "AddRecoveryActions", Guid.NewGuid(), id, view,
                new WorkspacePaneSnapshot(id, shell, AgentProfileId: account), false);
            var headers = view.ContextMenu!.Items.OfType<MenuItem>().Select(item => item.Header as string).ToArray();
            if (headers.Contains("Choose a conversation") != account.HasValue ||
                headers.Contains("New conversation") != account.HasValue ||
                headers.Contains("Start saved profile") == (shell == "generic" && account.HasValue))
                throw new InvalidOperationException("A pane offers conversations only for its own account.");
            view.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static void CheckEndedTerminals(AgentProfile work)
    {
        var registry = AgentSessionProfiles.Shared;
        var window = new TerminalWindow(true) { Width = 740, Height = 580 };
        var controller = Field(window, "controller")!;
        void Inventory(params SessionInfo[] sessions) =>
            controller.GetType().GetProperty("Sessions")!.SetValue(controller, sessions);
        try
        {
            window.Show();
            VisualConsistencyChecks.Flush(window);
            var first = new SessionInfo(Guid.NewGuid(), "cmd", 1, 1, 1, true, false);
            var second = first with { Id = Guid.NewGuid(), ProcessId = 2 };
            Inventory(first, second);
            window.RefreshInventory([first], first, connected: true);
            var layouts = (Dictionary<Guid, WorkspaceLayout>)typeof(TerminalWindow).GetProperty("layouts", Members)!.GetValue(window)!;
            var (screen, layout) = layouts.Single();
            var added = new WorkspacePane(Guid.NewGuid(), second.Id);
            if (!layout.TrySplit(screen, added, Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, out var split))
                throw new InvalidOperationException("Fixture split failed.");
            layouts[screen] = split;
            registry.Replace([new(first.Id, work.Id), new(second.Id, work.Id)]);
            Expect(window.CaptureMainWindow(), 2, work.Id, "both live agents");

            registry.Replace([new(first.Id, work.Id)]);
            Inventory(first);
            Expect(window.CaptureMainWindow(), 2, work.Id, "after an exit");

            registry.Replace([]);
            Inventory();
            Expect(window.CaptureMainWindow(), 2, work.Id, "after a lost connection");

            // A replaced host reports neither terminal. The window keeps both panes.
            window.RefreshInventory([], null, connected: true);
            var save = window.SaveMainSnapshotAsync(WorkspaceSnapshotKind.Automatic, null);
            Wait(window, () => save.IsCompleted);
            var stored = save.Result.Id is { } saved
                ? new WorkspaceSnapshotStore(StorePath()).Load(saved)?.Windows.Single()
                : throw new InvalidOperationException(save.Result.Message);
            Expect(stored, 2, work.Id, "autosaved after a replaced host");

            var remaining = layouts[screen];
            var ordinary = Guid.NewGuid();
            if (!remaining.TryUnbind(added.PaneId, second.Id, out var empty) || !empty.TryBind(added.PaneId, ordinary, out var reused))
                throw new InvalidOperationException("Fixture rebind failed.");
            layouts[screen] = reused;
            var captured = window.CaptureMainWindow()!.Tabs.SelectMany(tab => tab.Root.EnumeratePanes()).ToArray();
            if (captured.Single(pane => pane.Id == added.PaneId).AgentProfileId is not null ||
                captured.Single(pane => pane.Id != added.PaneId).AgentProfileId != work.Id)
                throw new InvalidOperationException("Wrong saved accounts after an ordinary terminal was opened later.");
        }
        finally { window.Close(); }
    }

    private static void CheckPaneWorkspaceWindow(AgentProfile work)
    {
        var registry = AgentSessionProfiles.Shared;
        var session = Guid.NewGuid();
        var type = typeof(TerminalWindow).Assembly.GetType("AL.Desktop.PaneWorkspaceWindow")!;
        // Never shown: showing it would connect to a session host.
        var window = (Window)Activator.CreateInstance(type, [(Guid?)session, TerminalTheme.Carbon, null, null, null])!;
        type.GetMethod("RefreshLayout", Members)!.Invoke(window, null);
        Guid? Saved() => ((WorkspacePaneSnapshot)((IWorkspaceWindow)window).CaptureWindow()!.Tabs.Single().Root).AgentProfileId;
        var ready = type.GetField("snapshotsReady", Members)!;
        var dirty = type.GetField("snapshotDirty", Members)!;
        ready.SetValue(window, true);
        dirty.SetValue(window, false);
        registry.Replace([new(session, work.Id)]);
        var saveScheduled = (bool)dirty.GetValue(window)!;
        ((DispatcherTimer)type.GetField("snapshotTimer", Members)!.GetValue(window)!).Stop();
        ready.SetValue(window, false);
        if (!saveScheduled || Saved() != work.Id)
            throw new InvalidOperationException("A profile that arrives later must schedule a save.");
        registry.Replace([]);
        if (Saved() != work.Id) throw new InvalidOperationException("The pane workspace lost its account.");
    }

    private static void Expect(WorkspaceWindowSnapshot? window, int count, Guid? account, string when)
    {
        var panes = window!.Tabs.SelectMany(tab => tab.Root.EnumeratePanes()).ToArray();
        if (panes.Length != count || panes.Any(pane => pane.AgentProfileId != account))
            throw new InvalidOperationException($"Wrong saved accounts {when}.");
    }

    private static object? Field(TerminalWindow window, string name) =>
        typeof(TerminalWindow).GetField(name, Members)!.GetValue(window);

    private static string StorePath() => (string)typeof(TerminalWindow).Assembly.GetType("AL.Desktop.WorkspaceStorage")!
        .GetMethod("DatabasePath", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(null, null)!;

    private static object? Invoke(TerminalWindow window, string method, params object[] arguments) =>
        typeof(TerminalWindow).GetMethod(method, Members)!.Invoke(window, arguments);

    private static T Find<T>(AlDialogHost host, string name) where T : Control =>
        host.Surface!.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    private static void Capture(TerminalWindow window, Action<Window, double> setScaling, string view)
    {
        foreach (var theme in new[] { TerminalTheme.All.Single(theme => theme.Name == "Paper"), TerminalTheme.Carbon })
        {
            VisualConsistencyChecks.SetTheme(window, theme);
            foreach (var scale in new[] { 1.0, 2.0 })
            {
                setScaling(window, scale);
                VisualConsistencyChecks.Flush(window);
                VisualConsistencyChecks.Capture(window, theme, scale, "recovery-" + view);
            }
        }
        setScaling(window, 1.0);
    }

    private static void Wait(TerminalWindow window, Func<bool> ready)
    {
        var timer = Stopwatch.StartNew();
        while (!ready())
        {
            if (timer.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException("Recovery dialog did not respond.");
            VisualConsistencyChecks.Flush(window);
            Thread.Sleep(1);
        }
        VisualConsistencyChecks.Flush(window);
    }
}
