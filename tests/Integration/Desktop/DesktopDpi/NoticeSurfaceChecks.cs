using System.Reflection;
using System.Runtime.CompilerServices;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>Who reaches the notice list of a window, and how the bar is used by keyboard.</summary>
internal static class NoticeSurfaceChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static void Run()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        try
        {
            ExpiryTimer();
            Keyboard();
            OneNoticePerResult();
            NothingDone();
            UnexpectedFailure();
            Reconnect();
            PaneWindow();
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        Console.WriteLine("PASS notices: keyboard history, one notice per result, reconnect, expiry timer and pane window");
    }

    private static void ExpiryTimer()
    {
        var time = new ManualTime();
        var log = new NoticeLog(time);
        var brush = Brushes.Gray;
        var bar = new StatusBarView(new(brush, brush, brush, brush, brush, brush, brush), null, time);
        void Refresh() => bar.Show(new(null, log.Current, 0, false, false), log.ExpiresIn);
        bar.Expired += Refresh;
        var window = new Window { Width = 600, Height = 100, Content = bar };
        window.Show();
        Flush(window);
        var timer = time.Timers.Single();

        log.Post("Saved.", NoticeSeverity.Success);
        Refresh();
        Flush(window);
        var message = Named<TextBlock>(window, "WorkspaceStatusMessage");
        Check(timer.Due == NoticeLog.Lifetime + TimeSpan.FromMilliseconds(50) && message.IsEffectivelyVisible,
            $"A result arms the timer for its 10 seconds: {timer.Due}");
        time.Advance(NoticeLog.Lifetime + TimeSpan.FromMilliseconds(50));
        timer.Fire();
        Flush(window);
        Check(!message.IsEffectivelyVisible && timer.Due == Timeout.InfiniteTimeSpan,
            "After 10 seconds the result leaves the bar.");

        log.Post("Saved again.", NoticeSeverity.Success);
        Refresh();
        window.Close();
        Flush(window);
        Check(timer.Disposed, "Closing the window stops the timer.");
        Refresh();
        timer.Fire();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Keyboard()
    {
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        try
        {
            window.Show();
            // Watched only: a writer would send its grid to the stand-in connection.
            StatusBarChecks.Attach(window, new SessionInfo(Guid.NewGuid(), "pwsh", 13001, 1, 1, false, false));
            Invoke(window, "Refresh");
            window.Terminal.Focus();
            Flush(window);
            var ran = 0;
            window.Notify("First", NoticeSeverity.Success);
            window.Notify("Second", NoticeSeverity.Warning, new("Try again", () =>
            {
                ran++;
                return Task.CompletedTask;
            }));
            for (var index = 0; index < 20; index++) window.Notify($"Later {index}", NoticeSeverity.Information);
            window.Notify("Newest", NoticeSeverity.Information);
            Flush(window);

            RunPalette(window, "Show notices");
            var list = Named<ListBox>(window, "NoticeList");
            ListBoxItem Focused() => window.FocusManager!.GetFocusedElement() as ListBoxItem ??
                throw new InvalidOperationException(
                    $"The keys are not on a notice: {window.FocusManager!.GetFocusedElement()}");
            Check(list.ItemCount == 23 && Focused() == list.ContainerFromIndex(0), "The history opens on the newest.");
            Press(window, Key.Down, PhysicalKey.ArrowDown);
            Check(list.SelectedIndex == 1 && Focused() == list.ContainerFromIndex(1), "Down moves to the next notice.");
            var scroll = list.GetVisualDescendants().OfType<ScrollViewer>().First();
            for (var index = 2; index <= 21; index++) Press(window, Key.Down, PhysicalKey.ArrowDown);
            Check(list.SelectedIndex == 21 && scroll.Offset.Y > 0, "The list scrolls with the keys.");
            Press(window, Key.Enter, PhysicalKey.Enter);
            Check(ran == 1 && !HistoryOpen(window) && window.Terminal.IsKeyboardFocusWithin,
                "Enter runs the action of the notice and the keys return to the terminal.");

            RunPalette(window, "Show notices");
            Check(HistoryOpen(window), "The history opens again.");
            Press(window, Key.Escape, PhysicalKey.Escape);
            Check(!HistoryOpen(window) && window.Terminal.IsKeyboardFocusWithin,
                "Esc closes the history and gives the keys back.");

            Check(Unavailable(window, "notices.dismiss") is null, "A shown notice can be dismissed.");
            RunPalette(window, "Dismiss notice");
            Check(window.Notices.Current is null && window.Notices.History.Count == 23, "The command dismisses it.");
            Check(Unavailable(window, "notices.dismiss") is not null, "Without a notice there is nothing to dismiss.");
        }
        finally
        {
            StatusBarChecks.Detach(window);
            window.Close();
        }
    }

    private static bool HistoryOpen(Window window) =>
        window.GetVisualDescendants().OfType<ListBox>().Any(list => list.Name == "NoticeList");

    private static void OneNoticePerResult()
    {
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        try
        {
            window.Show();
            Flush(window);
            // An account command whose start was cancelled, as the palette and the AL command console run it.
            Func<Task> cancelled = () =>
            {
                window.Notify("Agent launch cancelled.", NoticeSeverity.Information);
                return Task.CompletedTask;
            };
            var run = (Task)Invoke(window, "RunAccountCommandAsync", cancelled)!;
            SubstituteSessionHost.Wait(run);
            var outcome = run.GetType().GetProperty("Result")!.GetValue(run)!;
            Invoke(window, "ShowCommandResult", outcome);
            Check(window.Notices.History is [{ Severity: NoticeSeverity.Information }],
                "A cancellation is said once, as information.");

            // A split pane has its own connection.
            var leaf = new WorkspacePane(Guid.NewGuid(), Guid.NewGuid());
            var pane = new WorkspacePaneView(leaf, _ => { }, TerminalTheme.Carbon);
            Invoke(window, "ConfigurePaneMenu", leaf, pane);
            pane.Controller.Refuse("The split pane was refused.");
            Check(window.Notices.Current is { Text: "The split pane was refused.", Severity: NoticeSeverity.Warning },
                "What a split pane reports reaches the window.");
            SubstituteSessionHost.Wait(pane.DisposeAsync().AsTask());

            // The console: only the result of an executed command becomes a notice.
            Invoke(window, "OpenAlc");
            Flush(window);
            var input = Named<TextBox>(window, "CommandsInput");
            var said = window.Notices.History.Count;
            input.Text = "nothing.like.this";
            // The panel reads a new text on the next turn of the dispatcher.
            Flush(window);
            Click(window, "PreviewCommand");
            Check(Named<TextBlock>(window, "CommandsOutput").Text is { Length: > 0 }, "The preview error is in the panel.");
            var panel = window.GetVisualDescendants().OfType<CommandsPanel>().Single();
            panel.RefreshScope("The selected tab changed. Reopen the AL command console.");
            Flush(window);
            Check(window.Notices.History.Count == said, "Preview and scope text stays in the panel.");
            input.Text = AL.Commands.CapabilityRegistry.Theme;
            // The panel reads a new text on the next turn of the dispatcher.
            Flush(window);
            Click(window, "PreviewCommand");
            Click(window, "ExecuteCommand");
            Check(window.Notices.History.Count == said + 1 &&
                window.Notices.History[0].Severity == NoticeSeverity.Success, "An executed command says its result.");
        }
        finally { window.Close(); }
    }

    // The console runs an action that the person declines, or that returns early. Neither is a success.
    private static void NothingDone()
    {
        using var host = new SubstituteSessionHost();
        var terminals = new SubstituteTerminals();
        host.Answers = terminals.AnswerAsync;
        var only = terminals.Add(idle: false);
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        SubstituteSessionHost.Replace(window.Controller, host.OpenAsync);
        try
        {
            window.Show();
            SubstituteSessionHost.Wait(window.Controller.StartAsync());
            SubstituteSessionHost.Wait(window.Controller.AttachAsync(only.Id));
            SubstituteSessionHost.Wait(window.Controller.ClaimIfFreeAsync());
            SubstituteSessionHost.WaitUntil(() => window.Controller.CanWrite, "The terminal is not writable.");
            Flush(window);
            var view = Invoke(window, "get_ActiveViewId");

            var end = (Task)Invoke(window, "RunWorkspaceActionAsync",
                AL.Commands.CapabilityRegistry.EndSession, view!)!;
            Flush(window);
            Check(!end.IsCompleted && AlDialogHost.For(window).IsOpen, "Ending a terminal asks first.");
            Press(window, Key.Escape, PhysicalKey.Escape);
            Answered(window, end, "Terminal was not ended.");
            // The early return of a launch that is under way.
            var opening = typeof(TerminalWindow).GetField("openingScreen", Members)!;
            opening.SetValue(window, true);
            var create = (Task)Invoke(window, "RunWorkspaceActionAsync", AL.Commands.CapabilityRegistry.NewSession,
                view!)!;
            opening.SetValue(window, false);
            Answered(window, create, "No screen was opened.");
        }
        finally
        {
            window.Close();
            SubstituteSessionHost.Wait(window.Controller.DisposeAsync().AsTask());
        }

        static void Answered(TerminalWindow window, Task action, string expected)
        {
            SubstituteSessionHost.Wait(action);
            var outcome = action.GetType().GetProperty("Result")!.GetValue(action)!;
            Invoke(window, "ShowCommandResult", outcome);
            Check(window.Notices.Current is { Severity: NoticeSeverity.Information } said && said.Text == expected,
                $"An action that did nothing says so, as information: {window.Notices.Current}");
        }
    }

    private static void UnexpectedFailure()
    {
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        var dialog = new Window { Width = 200, Height = 100 };
        try
        {
            // Never shown, so it is not active: the person works in another program.
            UiFailureReporter.Post([window]);
            Check(!window.IsActive && window.Notices.History.Count == 1,
                "With no active window the first open one says that something failed.");

            window.Notices.Dismiss();
            window.Show();
            dialog.Show(window);
            dialog.Activate();
            Flush(window);
            // Only the dialog is offered, so that the window is reached through its owner.
            UiFailureReporter.Post([dialog]);
            Check(dialog.IsActive && window.Notices.Current?.Text == UiFailureReporter.Status,
                "A failure while a dialog is active reaches the window that owns it.");
        }
        finally
        {
            dialog.Close();
            window.Close();
        }
    }

    private static void Reconnect()
    {
        using var host = new SubstituteSessionHost();
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var succeed = false;
        var opens = 0;
        SubstituteSessionHost.Replace(window.Controller, async cancellation =>
        {
            opens++;
            await gate.Task.WaitAsync(cancellation);
            return succeed ? await host.OpenAsync(cancellation)
                : throw new InvalidOperationException(SessionErrorCodes.SessionLimit);
        });
        try
        {
            window.Show();
            Invoke(window, "Refresh");
            Flush(window);
            var reconnect = Named<Button>(window, "ReconnectHost");
            var offline = Named<Control>(window, "HostOffline");

            Click(window, "ReconnectHost");
            SubstituteSessionHost.WaitUntil(() => !reconnect.IsEnabled, "Reconnect is not marked as running.");
            Check(offline.IsEffectivelyVisible, "While it reconnects the bar still says that the host is offline.");
            Click(window, "ReconnectHost");
            gate.SetResult();
            SubstituteSessionHost.WaitUntil(() => reconnect.IsEnabled, "A failed reconnection does not end.");
            Check(window.Notices.Current is { Severity: NoticeSeverity.Failure } && offline.IsEffectivelyVisible,
                "A failed reconnection says why and can be tried again.");
            for (var turn = 0; turn < 20; turn++) Flush(window);
            Check(opens == 1, $"A second click while it reconnects starts no second connect: {opens}");

            succeed = true;
            Click(window, "ReconnectHost");
            SubstituteSessionHost.WaitUntil(() => window.Notices.History[0].Text == "Reconnected to the session host",
                "The reconnection does not succeed.");
            Flush(window);
            Check(window.Notices.Current is { Text: "Reconnected to the session host", Severity: NoticeSeverity.Success }
                && !offline.IsEffectivelyVisible &&
                Named<TextBlock>(window, "WorkspaceStatusMessage").Text == "Reconnected to the session host",
                "Success takes the place of the failure that is over.");
        }
        finally { window.Close(); }
    }

    private static void PaneWindow()
    {
        using var host = new SubstituteSessionHost();
        var window = new PaneWorkspaceWindow(null, TerminalTheme.Carbon);
        var directory = (SessionController)typeof(PaneWorkspaceWindow).GetField("directory", Members)!.GetValue(window)!;
        var succeed = false;
        SubstituteSessionHost.Replace(directory, cancellation => succeed ? host.OpenAsync(cancellation)
            : Task.FromException<Connection>(new InvalidOperationException(SessionErrorCodes.SessionLimit)));
        try
        {
            window.Show();
            window.Activate();
            SubstituteSessionHost.WaitUntil(() => window.Notices.Current is not null && !directory.Busy,
                "The pane window does not say why it has no host.");
            Flush(window);
            Check(Named<Control>(window, "HostOffline").IsEffectivelyVisible &&
                Named<TextBlock>(window, "WorkspaceStatusMessage").IsEffectivelyVisible,
                "The pane window has its own bar.");

            var before = window.Notices.History.Count;
            UiFailureReporter.Post([window]);
            Check(window.IsActive && window.Notices.History.Count == before + 1 &&
                window.Notices.Current is { Severity: NoticeSeverity.Failure, Action.Label: "Open log folder" } &&
                window.Notices.Current.Text == UiFailureReporter.Status,
                "An unexpected failure reaches the active pane window.");
            window.Notices.Dismiss();
            window.Notify(window.Notices.History[^1].Text, NoticeSeverity.Failure);

            succeed = true;
            // A pane operation under way does not swallow the click.
            typeof(PaneWorkspaceWindow).GetField("operating", Members)!.SetValue(window, true);
            Click(window, "ReconnectHost");
            SubstituteSessionHost.WaitUntil(() => window.Notices.History[0].Text == "Reconnected to the session host",
                "The pane window does not reconnect.");
            typeof(PaneWorkspaceWindow).GetField("operating", Members)!.SetValue(window, false);
            Flush(window);
            Check(window.Notices.Current?.Severity == NoticeSeverity.Success &&
                !Named<Control>(window, "HostOffline").IsEffectivelyVisible, "The pane window shows the success.");
        }
        finally { window.Close(); }
    }

    private static object? Invoke(object owner, string name, params object[] arguments) => owner.GetType()
        .GetMethods(Members).Single(method => method.Name == name && method.GetParameters().Length == arguments.Length)
        .Invoke(owner, arguments);

    private static string? Unavailable(TerminalWindow window, string id) =>
        ((IEnumerable<WorkspaceCommand>)Invoke(window, "Commands")!).Single(command => command.Id == id)
        .UnavailableReason;

    private static void RunPalette(TerminalWindow window, string title)
    {
        Click(window, "OpenCommandPalette");
        var input = Named<TextBox>(window, "PaletteInput");
        input.Text = title;
        Flush(window);
        Press(window, Key.Enter, PhysicalKey.Enter);
        Flush(window);
    }

    private static void Press(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, "");
        window.KeyRelease(key, RawInputModifiers.None, physical, "");
        Flush(window);
    }

    private static void Click(Window window, string name)
    {
        Named<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Flush(window);
    }

    private static void Flush(Window window) => VisualConsistencyChecks.Flush(window);

    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);
        internal List<ManualTimer> Timers { get; } = [];
        public override DateTimeOffset GetUtcNow() => now;
        internal void Advance(TimeSpan time) => now += time;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(() => callback(state)) { Due = dueTime };
            Timers.Add(timer);
            return timer;
        }
    }

    private sealed class ManualTimer(Action callback) : ITimer
    {
        internal TimeSpan Due { get; set; }
        internal bool Disposed { get; private set; }

        internal void Fire()
        {
            if (!Disposed) callback();
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            Due = dueTime;
            return !Disposed;
        }

        public void Dispose() => Disposed = true;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
