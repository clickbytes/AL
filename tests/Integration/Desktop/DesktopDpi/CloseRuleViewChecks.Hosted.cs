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

internal static partial class CloseRuleViewChecks
{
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
}
