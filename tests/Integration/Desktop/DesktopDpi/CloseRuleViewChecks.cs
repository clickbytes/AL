using System.Reflection;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>What Close pane, Close screen, Move to background and closing a window do to the terminals.</summary>
internal static partial class CloseRuleViewChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static void Run()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new Avalonia.Threading.AvaloniaSynchronizationContext());
        try
        {
            IdleTerminalEnds();
            BusyTerminalAsks();
            UnknownIsNeverIdle();
            BusyAfterTheAnswer();
            ScreenAsksOnce();
            PanesThatNeverEnd();
            WriterLostDuringTheQuestion();
            WindowClosedDuringTheQuestion();
            HostOffline();
            BackgroundTerminalsEndTogether();
            LastWindowSaysWhatKeepsRunning();
            PaneWindow();
            ProjectsAndLimit();
            Safeguards();
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        Console.WriteLine("PASS close rule: idle ends, busy or unknown asks once, shared and read-only terminals stay");
    }

    private static void IdleTerminalEnds()
    {
        using var open = new Open();
        var terminal = open.Terminals.Add(idle: true);
        var (screen, pane) = open.Show(terminal);
        var close = open.Window.ClosePaneAsync(screen, pane);
        open.Finish(close);
        Require(close.Result && !open.Asking && !open.Terminals.Running(terminal.Id),
            "An idle terminal did not end without a question.");
        Require(open.Screens == 0 && open.Saved().Count == 0, "The closed last screen stayed in the saved layout.");
        var snapshot = WorkspaceStorage.Open().Latest(open.Window.Workspace.Id)!;
        try
        {
            PaneWorkspaceWindow.OpenRestored(snapshot).Close();
            Require(false, "A session without screens opened as a pane window.");
        }
        catch (InvalidDataException refused)
        {
            Require(refused.Message == "The saved session has no screens.", refused.Message);
        }
    }

    private static void BusyTerminalAsks()
    {
        using var open = new Open();
        var terminal = open.Terminals.Add(idle: false);
        var (screen, pane) = open.Show(terminal);

        var close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
        var activity = open.Window.GetVisualDescendants().OfType<StatusBarView>().Single().Activity;
        Require(!activity.IsVisible, "A pending question still shows the terminal check as busy.");
        var cancel = open.Button("Cancel");
        Require(cancel is { IsDefault: true, IsCancel: true, IsFocused: true } &&
            open.Buttons.Count(button => button.IsDefault) == 1, "Cancel is not the default answer.");
        open.Press(Key.Enter, PhysicalKey.Enter);
        open.Finish(close);
        Require(activity.IsVisible, "Cancelling a question did not restore status bar feedback.");
        Require(!close.Result && open.Untouched(terminal) && open.Window.Notices.Current is
            { Text: "Nothing was closed.", Severity: NoticeSeverity.Information },
            "Enter did not cancel the question, or a cancelled close was not said as information.");

        close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
        open.Press(Key.Escape, PhysicalKey.Escape);
        open.Finish(close);
        Require(!close.Result && open.Untouched(terminal), "Esc did not cancel the question.");

        close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
        var again = open.Window.ClosePaneAsync(screen, pane);
        open.Finish(again);
        Require(!again.Result && open.Asking && open.Window.Notices.Current is { Text: var busy } &&
            busy.Contains("still busy"), "A second action asked a second question, or said nothing.");
        open.Answer("Move to background");
        open.Finish(close);
        Require(close.Result && open.Terminals.Running(terminal.Id) && !open.Terminals.AskedToEnd(terminal.Id) &&
            open.Screens == 0 && open.Said("keeps running in background."), "Move to background did not keep it running.");
        open.Until(() => open.Count == "1 in background", $"The status bar does not count it: {open.Count}");
        Require(open.Saved().Count == 0, "A pane moved to background came back with the saved layout.");

        using var ended = new Open();
        var other = ended.Terminals.Add(idle: false);
        var (otherScreen, otherPane) = ended.Show(other);
        close = ended.Question(() => ended.Window.ClosePaneAsync(otherScreen, otherPane), "Close pane?");
        ended.Answer("End terminal");
        ended.Finish(close);
        Require(close.Result && !ended.Terminals.Running(other.Id) && ended.Screens == 0,
            "End terminal did not end it and remove the pane.");
    }

    // Unknown, refused and late answers all have to ask.
    private static void UnknownIsNeverIdle()
    {
        foreach (var fail in new Action<Open>[]
        {
            _ => { },
            open => open.Terminals.RefuseIdle = true,
            open =>
            {
                open.Terminals.IdleDelay = TimeSpan.FromMilliseconds(800);
                open.Window.Controller.IdleAnswerLimit = TimeSpan.FromMilliseconds(100);
            }
        })
        {
            using var open = new Open();
            fail(open);
            // The first case is a terminal whose host cannot tell. The others would be idle if they were heard.
            var unknown = !open.Terminals.RefuseIdle && open.Terminals.IdleDelay == TimeSpan.Zero;
            var terminal = open.Terminals.Add(idle: unknown ? null : true);
            var (screen, pane) = open.Show(terminal);
            if (open.Terminals.RefuseIdle)
                UiFailureReporter.Ledger.Expect("Idle state of a terminal", typeof(SessionProtocolException));
            var close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
            open.Press(Key.Escape, PhysicalKey.Escape);
            open.Finish(close);
            Require(open.Untouched(terminal), "An unknown terminal was treated as idle.");
            // The late answer is read before the host goes. This call waits its turn behind it.
            open.Wait(open.Window.Controller.HoldAsync(terminal.Id));
        }
    }

    private static void BusyAfterTheAnswer()
    {
        using var open = new Open();
        open.Terminals.StartsProgramAfterAnswer = true;
        var terminal = open.Terminals.Add(idle: true);
        var (screen, pane) = open.Show(terminal);
        var close = open.Window.ClosePaneAsync(screen, pane);
        open.Finish(close);
        Require(!close.Result && open.Terminals.Running(terminal.Id) && open.Screens == 1 &&
            open.Said("so it was not ended and its pane stays."),
            "A terminal that became busy after the query was ended or lost its pane.");
        Require(open.Saved().SequenceEqual([terminal.Id]), "The kept pane is missing from the saved layout.");
    }

    private static void ScreenAsksOnce()
    {
        using var open = new Open();
        var first = open.Terminals.Add(idle: false);
        var second = open.Terminals.Add(idle: false);
        var (screen, _) = open.Show(first);
        open.Split(screen, second);

        var close = open.Question(() => open.Window.CloseScreenAsync(screen), "Close screen?");
        var text = string.Join(' ', open.Dialog.GetVisualDescendants().OfType<TextBlock>().Select(label => label.Text));
        Require(text.Contains("2 terminals on this screen may still be running something"),
            $"One question does not tell how many: {text}");
        open.Answer("End terminals");
        open.Finish(close);
        Require(close.Result && !open.Asking && !open.Terminals.Running(first.Id) &&
            !open.Terminals.Running(second.Id) && open.Screens == 0, "The answer did not apply to the whole screen.");
        Require(open.Said("2 ended"), "The close outcome did not count the two confirmed process exits.");
    }

    private static void PanesThatNeverEnd()
    {
        // Read-only here, because another window controls it.
        using (var open = new Open())
        {
            var terminal = open.Terminals.Add(idle: true);
            open.Terminals.GiveToAnotherWindow(terminal.Id);
            var (screen, pane) = open.Show(terminal);
            var close = open.Window.ClosePaneAsync(screen, pane);
            open.Finish(close);
            Require(close.Result && !open.Asking && open.Terminals.Running(terminal.Id) &&
                !open.Terminals.AskedToEnd(terminal.Id) && open.Screens == 0 &&
                open.Said("is read-only here, so it keeps running."), "A read-only pane ended its terminal.");
        }

        // The same terminal in two panes.
        using (var open = new Open())
        {
            var terminal = open.Terminals.Add(idle: true);
            var (screen, pane) = open.Show(terminal);
            var copy = open.Split(screen, terminal);
            var close = open.Window.ClosePaneAsync(screen, copy);
            open.Finish(close);
            Require(close.Result && !open.Asking && open.Terminals.Running(terminal.Id) &&
                !open.Terminals.AskedToEnd(terminal.Id), "A pane ended a terminal that another pane shows.");
            Require(open.Saved().SequenceEqual([terminal.Id]), "The remaining pane is missing from the saved layout.");
        }

        // Shown in another window.
        using (var open = new Open())
        {
            var terminal = open.Terminals.Add(idle: true);
            var (screen, pane) = open.Show(terminal);
            open.Window.OpenTerminalWindows = () => [new OtherWindow(terminal.Id)];
            var close = open.Window.ClosePaneAsync(screen, pane);
            open.Finish(close);
            Require(close.Result && !open.Asking && open.Terminals.Running(terminal.Id) &&
                !open.Terminals.AskedToEnd(terminal.Id), "A pane ended a terminal that another window shows.");
        }
    }

    private static void WriterLostDuringTheQuestion()
    {
        using var open = new Open();
        var terminal = open.Terminals.Add(idle: false);
        var (screen, pane) = open.Show(terminal);
        var close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
        open.Terminals.GiveToAnotherWindow(terminal.Id);
        open.Answer("End terminal");
        open.Finish(close);
        Require(!close.Result && open.Terminals.Running(terminal.Id) && open.Screens == 1 &&
            open.Said("so it was not ended and its pane stays."),
            "A terminal that another window took was ended from here, or lost its pane.");
    }

    private static void WindowClosedDuringTheQuestion()
    {
        var open = new Open();
        var terminal = open.Terminals.Add(idle: false);
        var (screen, pane) = open.Show(terminal);
        var close = open.Question(() => open.Window.ClosePaneAsync(screen, pane), "Close pane?");
        open.Dispose();
        open.Finish(close);
        Require(!close.Result && open.Terminals.Running(terminal.Id) && !open.Terminals.AskedToEnd(terminal.Id),
            "Closing the window while the question was open ended the terminal.");
    }

    // Without the host the view closes and nothing ends, whatever the terminal does.
    private static void HostOffline()
    {
        foreach (var wholeScreen in (bool[])[false, true])
        {
            using var open = new Open();
            var terminal = open.Terminals.Add(idle: true);
            var (screen, pane) = open.Show(terminal);
            // As when the host is lost: the connection and the terminal go in one step. A resize that is still queued
            // would otherwise look for the host and say that there is none.
            StatusBarChecks.Detach(open.Window);
            Invoke(open.Window.Controller, "ResetAttachment");
            var said = open.Window.Notices.History.Count;
            var close = wholeScreen ? open.Window.CloseScreenAsync(screen) : open.Window.ClosePaneAsync(screen, pane);
            open.Finish(close);
            Require(close.Result && !open.Asking && open.Screens == 0 && open.Terminals.Running(terminal.Id) &&
                !open.Terminals.AskedToEnd(terminal.Id), "Without the host a pane could not be closed, or ended.");
            Require(open.Window.Notices.History.Count == said + 1 && open.Window.Notices.Current is
                { Severity: NoticeSeverity.Warning } notice && notice.Text.StartsWith("The session host is offline"),
                "Closing without the host did not say in one warning that nothing was ended: " +
                string.Join(" | ", open.Window.Notices.History.Select(entry => $"{entry.Severity} {entry.Text}")));
        }
    }

    private static void BackgroundTerminalsEndTogether()
    {
        using var open = new Open();
        var free = open.Terminals.Add(idle: false);
        var controlled = open.Terminals.Add(idle: false);
        open.Terminals.GiveToAnotherWindow(controlled.Id);
        open.Wait(open.Window.Controller.RefreshListAsync());
        var end = () => (Task)typeof(TerminalWindow).GetMethod("EndBackgroundTerminalsAsync", Members)!
            .Invoke(open.Window, null)!;

        var run = open.Question(end, "End 2 terminals in background?");
        open.Press(Key.Escape, PhysicalKey.Escape);
        open.Finish(run);
        Require(open.Terminals.Running(free.Id) && !open.Terminals.AskedToEnd(free.Id), "Cancel ended a terminal.");

        run = open.Question(end, "End 2 terminals in background?");
        open.Answer("End terminals");
        open.Finish(run);
        Require(!open.Terminals.Running(free.Id) && open.Terminals.Running(controlled.Id) &&
            open.Said("another window controls it."), "A controlled terminal was not skipped and named.");
    }

    private static void LastWindowSaysWhatKeepsRunning()
    {
        var preferences = DesktopPreferencesStore.Open();
        preferences.Update(current => current with { SilenceRunningNotice = false });
        try
        {
            var open = new Open();
            var terminal = open.Terminals.Add(idle: true);
            open.Show(terminal);
            open.Window.ClosesAsLastWindow = () => true;
            open.Window.Close();
            open.Until(() => open.Asking, "The last window closed without saying what keeps running.");
            Require(AlDialogHost.For(open.Window).Title == "Close window?" && open.Dialog.GetVisualDescendants()
                .OfType<TextBlock>().Any(label => label.Text == "1 terminal keeps running. Open AL to return to it."),
                "The notice of the last window has another text.");
            open.Press(Key.Escape, PhysicalKey.Escape);
            Dispatcher.UIThread.RunJobs();
            Require(open.Window.IsVisible, "Cancel closed the window.");

            open.Window.Close();
            open.Until(() => open.Asking, "The notice did not come again.");
            open.Dialog.GetVisualDescendants().OfType<CheckBox>().Single().IsChecked = true;
            open.Answer("Close window");
            open.Until(() => !open.Window.IsVisible, "Close window left the window open.");
            Require(open.Terminals.Running(terminal.Id) && !open.Terminals.AskedToEnd(terminal.Id),
                "Closing the window ended a terminal.");
            Require(preferences.ReadForStart().Preferences.SilenceRunningNotice, "Do not show again was not saved.");
            open.Dispose();

            using var silenced = new Open();
            var other = silenced.Terminals.Add(idle: false);
            silenced.Show(other);
            silenced.Window.ClosesAsLastWindow = () => true;
            silenced.Window.Close();
            silenced.Until(() => !silenced.Window.IsVisible, "A silenced notice still held the window.");
            Require(silenced.Terminals.Running(other.Id), "Closing the window ended a terminal.");
        }
        finally { preferences.Update(current => current with { SilenceRunningNotice = false }); }
    }

    private static void PaneWindow()
    {
        using (var open = new Panes(idle: true, count: 2))
        {
            foreach (var index in new[] { 0, 1 })
                foreach (var name in new[] { "Split right", "Split down", "Close pane" })
                {
                    var tip = ToolTip.GetTip(open.HeaderButton(index, name)) as string;
                    Require(tip?.StartsWith(name, StringComparison.Ordinal) == true &&
                        !tip.Contains("agent", StringComparison.Ordinal), $"The tooltip of {name} is wrong: {tip}");
                }
            open.Activate(0);
            open.HeaderButton(1, "Close pane").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            open.Until(() => open.Idle && open.Count == 1, "Close on the other header did not remove a pane.");
            Require(!open.Terminals.Running(open.Sessions[1]) && open.Terminals.Running(open.Sessions[0]),
                "Close on a header ended the terminal of another pane.");
        }

        using (var open = new Panes(idle: false, count: 2))
        {
            var (closed, kept) = (open.Sessions[1], open.Sessions[0]);
            open.Activate(1);
            open.Click("Close pane");
            open.Until(() => AlDialogHost.For(open.Window).IsOpen, "The pane window did not ask.");
            open.Answer("Cancel");
            open.Until(() => open.Idle, "Cancel did not end the action.");
            Require(open.Count == 2 && !open.Terminals.AskedToEnd(closed), "Cancel changed the pane window.");
            open.Click("Close pane");
            open.Until(() => AlDialogHost.For(open.Window).IsOpen, "The pane window did not ask again.");
            open.Answer("End terminal");
            open.Until(() => open.Idle && open.Count == 1, "End terminal did not remove the pane.");
            Require(!open.Terminals.Running(closed) && open.Terminals.Running(kept), "Another terminal was ended.");
            Require(open.CloseAndRead().SequenceEqual([kept]), "The saved layout of the pane window is wrong.");
        }

        using (var open = new Panes(idle: true, count: 1))
        {
            open.Click("Close pane");
            open.Until(() => !open.Window.IsVisible, "The last pane did not close the window.");
            Require(!open.Terminals.Running(open.Sessions[0]), "The idle terminal of the last pane did not end.");
            Require(open.Read().Count == 0, "The closed last pane came back with the saved layout.");
        }

        using (var open = new Panes(idle: false, count: 1))
        {
            open.Click("Move to background");
            open.Until(() => !open.Window.IsVisible, "The last pane did not leave the window.");
            Require(open.Terminals.Running(open.Sessions[0]) && !open.Terminals.AskedToEnd(open.Sessions[0]),
                "Move to background ended the terminal.");
        }
    }

    // Removing from a project asks nothing and offers Undo. The host limit leads to the terminals that hold it.
    private static void ProjectsAndLimit()
    {
        using var open = new Open();
        var window = open.Window;
        var workspace = window.Workspace.Id;
        var store = WorkspaceStorage.Projects();
        store.Create("Close checks");
        var project = store.Load().Projects.Single(item => item.Name == "Close checks").Id;
        store.Assign(workspace, project, "Close checks session");
        ProjectFolders.Save(project, Path.GetTempPath());
        var folder = ProjectFolders.Load()[project];
        open.Wait((Task)Invoke(window, "RefreshProjectsAsync")!);

        open.Wait((Task)Invoke(window, "RemoveSessionFromProjectAsync")!);
        Require(!open.Asking && !WorkspaceStorage.Projects().Load().Membership.ContainsKey(workspace),
            "Remove from project asked, or did not remove.");
        Undo("Session removed from the project.");
        Require(WorkspaceStorage.Projects().Load().Membership.GetValueOrDefault(workspace) == project,
            "Undo did not return the session to its project.");

        open.Wait(window.ChangeProjectFolderAsync(project, null));
        Require(!open.Asking && !ProjectFolders.Load().ContainsKey(project), "The project folder was not cleared.");
        Undo("Project folder cleared.");
        Require(ProjectFolders.Load().GetValueOrDefault(project) == folder, "Undo did not restore the project folder.");

        open.Terminals.AtSessionLimit = true;
        open.Wait(window.Controller.CreateAsync("cmd", (80, 24)));
        Require(window.Notices.Current?.Action?.Label == "Show background terminals",
            "The session limit offers no way to the terminals in background.");

        void Undo(string text)
        {
            var notice = window.Notices.Current;
            Require(notice is { Severity: NoticeSeverity.Success, Action.Label: "Undo" } && notice.Text == text,
                $"No Undo for: {text} ({notice})");
            open.Wait(notice!.Action!.Run());
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed record OtherWindow(Guid Session) : IAgentWindow
    {
        public Guid? ViewedSession => null;
        public bool FlashesForAgents => false;
        public bool Shows(Guid session) => session == Session;
    }

    private static object Member(object owner, string name) =>
        owner.GetType().GetField(name, Members) is { } field ? field.GetValue(owner)!
            : owner.GetType().GetProperty(name, Members)!.GetValue(owner)!;

    private static object? Invoke(object owner, string method, params object?[] arguments) =>
        owner.GetType().GetMethod(method, Members)!.Invoke(owner, arguments);

    /// <summary>A window of a session whose host is the substitute.</summary>
    private abstract class Hosted<T> : IDisposable where T : Window
    {
        private readonly SubstituteSessionHost host;
        private readonly bool shared;
        protected readonly List<SessionController> Connected = [];

        /// <param name="sharing">Another window of the same host, or null for a host of its own.</param>
        protected Hosted(Hosted<T>? sharing = null)
        {
            shared = sharing is not null;
            host = sharing?.host ?? new();
            Terminals = sharing?.Terminals ?? new();
            host.Answers = Terminals.AnswerAsync;
        }

        internal SubstituteTerminals Terminals { get; }
        internal abstract T Window { get; }
        internal bool Asking => AlDialogHost.For(Window).IsOpen;
        internal Control Dialog => AlDialogHost.For(Window).Surface!;
        internal IEnumerable<Button> Buttons => Dialog.GetVisualDescendants().OfType<Button>();
        internal Button Button(string caption) =>
            Buttons.Single(button => WorkspaceButtonStyle.GetCaption(button.Content) == caption);

        protected Task<Connection> OpenHost(CancellationToken cancellation) => host.OpenAsync(cancellation);

        protected void Connect(SessionController controller)
        {
            SubstituteSessionHost.Replace(controller, OpenHost);
            Connected.Add(controller);
            Wait(controller.StartAsync());
        }

        internal void Wait(Task task) => SubstituteSessionHost.Wait(task);
        internal void Until(Func<bool> done, string what)
        {
            try { SubstituteSessionHost.WaitUntil(done, what); }
            catch (TimeoutException) { throw new TimeoutException($"{what} {State}"); }
        }

        /// <summary>What a check that waited in vain says about the window.</summary>
        private string State => $"Visible {Window.IsVisible}, dialog {AlDialogHost.For(Window).Title ?? "none"}, notices: " +
            string.Join(" | ", Notices.History.Select(notice => $"{notice.Severity} {notice.Text}"));

        protected abstract NoticeLog Notices { get; }

        internal void Answer(string caption)
        {
            Button(caption).RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }

        internal void Press(Key key, PhysicalKey physical)
        {
            Window.KeyPress(key, RawInputModifiers.None, physical, null);
            Dispatcher.UIThread.RunJobs();
        }

        public virtual void Dispose()
        {
            // The host goes only after the window has left its terminals.
            if (Window.IsVisible)
            {
                var closed = false;
                Window.Closed += (_, _) => closed = true;
                Window.Close();
                Until(() => closed, "The window did not close.");
            }
            foreach (var controller in Connected) Wait(controller.DisposeAsync().AsTask());
            if (!shared) host.Dispose();
        }
    }

    private sealed class Open : Hosted<TerminalWindow>
    {
        private bool disposed;

        internal Open(Open? sharing = null) : base(sharing)
        {
            Window.OpenTerminalWindows = () => [];
            Window.Show();
            Connect(Window.Controller);
        }

        internal override TerminalWindow Window { get; } = new(diagnostic: true) { Width = 900, Height = 580 };
        protected override NoticeLog Notices => Window.Notices;

        private WindowPaneState State => (WindowPaneState)Member(Window, "paneState");

        internal int Screens => ((WorkspaceTabs)Member(Window, "tabs")).Views.Count;

        internal string? Count => Window.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Name == "BackgroundTerminals").Content as string;

        /// <summary>Gives the terminal a screen, as selecting it does.</summary>
        internal (Guid Screen, Guid Pane) Show(SessionInfo terminal)
        {
            Wait(Window.Controller.RefreshListAsync());
            Wait(Window.Controller.AttachAsync(terminal.Id, keepTabs: true));
            Wait(Window.Controller.ClaimIfFreeAsync());
            Until(() => Window.Controller.Frame is not null, "The terminal has no screen content.");
            var screen = State.DisplayedScreen ?? throw new InvalidOperationException("No screen for the terminal.");
            return (screen, State.Layouts[screen].Panes.Single().PaneId);
        }

        internal Guid Split(Guid screen, SessionInfo terminal)
        {
            var current = State.Layouts[screen];
            var other = new WorkspacePane(Guid.NewGuid(), terminal.Id);
            if (!WorkspaceLayout.TryRestore(new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50,
                    current.Root, other), current.ActivePaneId, out var layout))
                throw new InvalidOperationException("Invalid split fixture.");
            var view = new WorkspacePaneView(other, _ => { }, TerminalTheme.Carbon);
            State.Views.Add(other.PaneId, view);
            Connect(view.Controller);
            Wait(view.Controller.AttachAsync(terminal.Id));
            Wait(view.Controller.ClaimIfFreeAsync());
            Invoke(Window, "ConfigurePaneMenu", other, view);
            Invoke(Window, "ShowPaneLayout", layout);
            Dispatcher.UIThread.RunJobs();
            return other.PaneId;
        }

        /// <summary>Starts an action that has to ask, and returns once it asks.</summary>
        internal TTask Question<TTask>(Func<TTask> action, string title) where TTask : Task
        {
            var task = action();
            Until(() => task.IsCompleted || Asking, $"Nothing was asked: {title}");
            Require(!task.IsCompleted && AlDialogHost.For(Window).Title == title,
                $"Expected the question {title}, got {AlDialogHost.For(Window).Title}.");
            return task;
        }

        internal void Finish(Task task)
        {
            Wait(task);
            Dispatcher.UIThread.RunJobs();
        }

        internal bool Untouched(SessionInfo terminal) =>
            Terminals.Running(terminal.Id) && !Terminals.AskedToEnd(terminal.Id) && Screens == 1;

        internal bool Said(string part) =>
            Window.Notices.History.Any(notice => notice.Text.Contains(part, StringComparison.Ordinal));

        /// <summary>Closes the window and returns the terminals of the saved layout of its session.</summary>
        internal IReadOnlyList<Guid> Saved()
        {
            var session = Window.Workspace.Id;
            var closed = false;
            Window.Closed += (_, _) => closed = true;
            Window.Close();
            Until(() => closed, "The window did not close.");
            return SavedTerminals(session);
        }

        public override void Dispose()
        {
            if (disposed) return;
            disposed = true;
            base.Dispose();
        }
    }

    private static IReadOnlyList<Guid> SavedTerminals(Guid session) =>
        (WorkspaceStorage.Open().Latest(session) ?? throw new InvalidOperationException("No layout was saved."))
            .Windows.SelectMany(window => window.Tabs).SelectMany(tab => tab.Root.EnumeratePanes())
            .Where(pane => pane.Session is not null).Select(pane => pane.Session!.SessionId).ToArray();

    private sealed class Panes : Hosted<PaneWorkspaceWindow>
    {
        private readonly WorkspacePane[] leaves;

        internal Panes(bool idle, int count)
        {
            Window.OpenTerminalWindows = () => [];
            var directory = (SessionController)Member(Window, "directory");
            var terminals = Enumerable.Range(0, count).Select(_ => Terminals.Add(idle)).ToArray();
            Sessions = terminals.Select(terminal => terminal.Id).ToArray();
            SubstituteSessionHost.Replace(directory, OpenHost);
            Connected.Add(directory);
            Window.Show();
            Until(() => directory.Connected && (bool)Member(Window, "snapshotsReady") && Idle,
                "The pane window did not open.");
            leaves = Sessions.Select(id => new WorkspacePane(Guid.NewGuid(), id)).ToArray();
            WorkspaceNode root = count == 1 ? leaves[0]
                : new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50, leaves[0], leaves[1]);
            if (!WorkspaceLayout.TryRestore(root, leaves[0].PaneId, out var layout))
                throw new InvalidOperationException("Invalid pane window fixture.");
            var views = (Dictionary<Guid, WorkspacePaneView>)Member(Window, "panes");
            views.Clear();
            typeof(PaneWorkspaceWindow).GetField("layout", Members)!.SetValue(Window, layout);
            Invoke(Window, "RefreshLayout");
            foreach (var leaf in leaves)
            {
                var controller = views[leaf.PaneId].Controller;
                Connect(controller);
                Wait(controller.AttachAsync(leaf.SessionId!.Value));
                Wait(controller.ClaimIfFreeAsync());
            }
            Wait(directory.RefreshListAsync());
        }

        internal override PaneWorkspaceWindow Window { get; } = new(null, TerminalTheme.Carbon);
        protected override NoticeLog Notices => Window.Notices;
        internal Guid[] Sessions { get; }
        internal bool Idle => !(bool)Member(Window, "operating");
        internal int Count => ((Dictionary<Guid, WorkspacePaneView>)Member(Window, "panes")).Count;

        internal void Activate(int index) => typeof(PaneWorkspaceWindow).GetMethod("Activate", Members, [typeof(Guid)])!
            .Invoke(Window, [leaves[index].PaneId]);

        internal Button HeaderButton(int index, string name)
        {
            VisualConsistencyChecks.Flush(Window);
            var view = ((Dictionary<Guid, WorkspacePaneView>)Member(Window, "panes"))[leaves[index].PaneId];
            return view.Header.GetVisualDescendants().OfType<Button>()
                .SingleOrDefault(button => AutomationProperties.GetName(button) == name)
                ?? throw new InvalidOperationException($"Pane header {index} has no button {name}.");
        }

        internal void Click(string caption)
        {
            // The buttons are off during an action, and a click that is raised here would be dropped.
            Until(() => Idle, $"The window was too busy for {caption}.");
            var tools = (Panel)Member(Window, "tools");
            tools.Children.OfType<Button>().Single(button => WorkspaceButtonStyle.GetCaption(button.Content) == caption)
                .RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }

        internal IReadOnlyList<Guid> Read() => SavedTerminals(Window.Workspace.Id);

        internal IReadOnlyList<Guid> CloseAndRead()
        {
            var closed = false;
            Window.Closed += (_, _) => closed = true;
            Window.Close();
            Until(() => closed, "The pane window did not close.");
            return Read();
        }
    }
}
