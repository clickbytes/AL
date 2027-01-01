using System.Reflection;
using AL.Agents;
using AL.Desktop;
using AL.Discovery;
using AL.Session.Client;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

/// <summary>A restored agent pane starts nothing until the person asks and says yes to the review.</summary>
internal static class RestoredAgentPaneChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        var root = Directory.CreateTempSubdirectory("al-restored-agent-");
        var store = AgentProfileStore.OpenDefault();
        var account = store.Attach("Restored", "claude",
            Directory.CreateDirectory(Path.Combine(root.FullName, "account")).FullName);
        var passed = false;
        try
        {
            var tool = Path.Combine(root.FullName, "claude.exe");
            File.Copy(Environment.ProcessPath!, tool);
            ClosedDuringTheReview(account.Id, root.FullName, tool);
            ChangedDuringTheReview(account.Id, root.FullName, tool);
            CancelledAndMissingAccount(account, root.FullName, tool, store);
            passed = true;
        }
        finally
        {
            foreach (var profile in store.List().Where(item => item.Id == account.Id)) store.Remove(profile);
            SynchronizationContext.SetSynchronizationContext(previous);
            if (passed) root.Delete(recursive: true);
            else Console.WriteLine($"Restored agent pane test files kept: {root.FullName}");
        }
        Console.WriteLine("PASS a restored agent pane starts nothing on its own, after a cancel, without its account " +
            "or after it changed during the review");
    }

    private static void ClosedDuringTheReview(Guid account, string folder, string tool)
    {
        using var pane = new Restored(account, folder, tool);
        var closed = false;
        pane.Window.Closed += (_, _) => closed = true;
        pane.Dialogs.OnReview = pane.Window.Close;
        pane.Press("New conversation");
        pane.Until(() => closed && pane.Dialogs.Reviews == 1, "The window did not close during the review.");
        pane.Settle();
        Require(pane.Created == 0 && !pane.Said("Agent launch cancelled.") && !pane.Said("Started"),
            "A window that closed during the review started something or spoke.");
    }

    private static void ChangedDuringTheReview(Guid account, string folder, string tool)
    {
        using var pane = new Restored(account, folder, tool);
        pane.Dialogs.Approves = true;
        pane.Dialogs.OnReview = pane.ForgetSavedPane;
        pane.Press("New conversation");
        pane.Until(() => pane.Said("The saved pane changed. Nothing was started."),
            "A pane that changed during the review was not reported.");
        pane.Settle();
        Require(pane.Created == 0 && pane.Dialogs.Reviews == 1, "A pane that changed during the review was started.");
    }

    private static void CancelledAndMissingAccount(AgentProfile account, string folder, string tool, AgentProfileStore store)
    {
        using var pane = new Restored(account.Id, folder, tool);
        pane.Settle();
        Require(pane.Created == 0 && pane.Dialogs.Reviews == 0, "A restored agent pane started something on its own.");
        Require(pane.Items.Contains("Choose a conversation") && pane.Items.Contains("New conversation") &&
            !pane.Items.Contains("Start saved profile"), "The menu of a restored agent pane is wrong.");

        pane.Press("New conversation");
        pane.Until(() => pane.Said("Agent launch cancelled."), "A cancelled review was not reported.");
        Require(pane.Created == 0 && pane.Dialogs.Reviews == 1, "A cancelled review started something.");

        store.Remove(account);
        pane.Press("Choose a conversation");
        pane.Until(() => pane.Said("The saved account no longer exists. Nothing was started."),
            "A missing account was not reported.");
        pane.Settle();
        Require(pane.Created == 0 && pane.Dialogs.Reviews == 1, "A missing account was not refused before the review.");
    }

    private static void Require(bool success, string message)
    {
        if (!success) throw new InvalidOperationException("Restored agent pane: " + message);
    }

    /// <summary>A terminal window restored from a saved layout of one agent pane.</summary>
    private sealed class Restored : IDisposable
    {
        private readonly SubstituteSessionHost host;
        private readonly SubstituteTerminals terminals = new();
        private int created;

        internal Restored(Guid account, string folder, string tool)
        {
            host = new SubstituteSessionHost
            {
                Answers = (request, reply) =>
                {
                    if (request.Op.StartsWith("create", StringComparison.Ordinal)) Interlocked.Increment(ref created);
                    return terminals.AnswerAsync(request, reply);
                }
            };
            Dialogs = new(folder);
            var saved = new WorkspacePaneSnapshot(Guid.NewGuid(), "generic", AgentProfileId: account);
            var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), saved.Id, saved);
            var snapshot = new WorkspaceSnapshot(
                new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, null, WorkspaceSnapshotKind.Automatic,
                    WorkspaceSnapshot.CurrentSchemaVersion),
                [new(Guid.NewGuid(), WorkspaceWindowMode.Normal, "Carbon", tab.Id, [tab])]);
            Window = new TerminalWindow(diagnostic: true, workspace: new WorkspaceContext(snapshot.Info.WorkspaceId))
            {
                Width = 900, Height = 580, StartDialogs = Dialogs,
                StartLookup = adapter => AgentExecutables.ForAdapter(adapter, tool)
            };
            Window.OpenTerminalWindows = () => [];
            host.Serve(Window.Controller);
            var plans = WorkspaceRestorePlanner.Plan(snapshot, new HashSet<string> { "generic" },
                TerminalTheme.All.Select(theme => theme.Name).ToHashSet(), null);
            var shown = (Task<TerminalWindow.PreparedWindow>)typeof(TerminalWindow)
                .GetMethod("ShowRestoredMainWindowAsync", Members)!
                .Invoke(Window, [snapshot.Windows.Single(), plans, false, null, false])!;
            SubstituteSessionHost.Wait(shown);
            var state = (WindowPaneState)typeof(TerminalWindow).GetField("paneState", Members)!.GetValue(Window)!;
            // The pane connects through the substitute, as the window does.
            foreach (var view in state.Views.Values) host.Serve(view.Controller);
            SubstituteSessionHost.Wait(shown.Result.Attach());
            Window.CompleteWorkspaceResume();
            View = state.Views.Values.Single();
            Dispatcher.UIThread.RunJobs();
        }

        internal TerminalWindow Window { get; }
        internal ScriptedDialogs Dialogs { get; }
        internal int Created => created;
        private WorkspacePaneView View { get; }
        private IEnumerable<MenuItem> Menu => View.ContextMenu!.Items.OfType<MenuItem>();
        internal string[] Items => Menu.Select(item => item.Header as string ?? "").ToArray();

        internal void Press(string item)
        {
            Menu.Single(entry => entry.Header as string == item)
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>The pane stops being the saved one, as when something else has filled it.</summary>
        internal void ForgetSavedPane() => ((Dictionary<Guid, WorkspacePaneSnapshot>)typeof(TerminalWindow)
            .GetProperty("restoredPaneBindings", Members)!.GetValue(Window)!).Clear();

        internal bool Said(string part) =>
            Window.Notices.History.Any(notice => notice.Text.Contains(part, StringComparison.Ordinal));

        internal void Until(Func<bool> done, string what) => SubstituteSessionHost.WaitUntil(done, what);

        /// <summary>Gives a start that should not happen the time to show itself.</summary>
        internal void Settle()
        {
            var end = DateTime.UtcNow + TimeSpan.FromMilliseconds(300);
            while (DateTime.UtcNow < end)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(10);
            }
        }

        public void Dispose()
        {
            if (Window.IsVisible)
            {
                var closed = false;
                Window.Closed += (_, _) => closed = true;
                Window.Close();
                Until(() => closed, "The restored window did not close.");
            }
            host.Dispose();
        }
    }

    private sealed class ScriptedDialogs(string folder) : IAgentStartDialogs
    {
        internal int Reviews;
        internal Action? OnReview;
        internal bool Approves;

        public Task<bool> ConfirmAsync(string title, string message, string action) => Task.FromResult(true);
        public Task<CliCandidate?> PickExecutableAsync() => Task.FromResult<CliCandidate?>(null);
        public Task<string?> PickFolderAsync(string title, string? proposed = null) => Task.FromResult<string?>(folder);

        // The person cancels every review unless the check says otherwise.
        public Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string directory)
        {
            Reviews++;
            OnReview?.Invoke();
            return Task.FromResult(Approves ? directory : null);
        }
    }
}
