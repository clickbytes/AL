using System.Diagnostics;
using System.Reflection;
using AL.Desktop;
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

/// <summary>The Sessions and Resources pages act on what they show, and recovery serves every window.</summary>
internal static class SessionPageChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run()
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        try
        {
            WindowDestinations();
            SessionList();
            ResourceRows();
            RemovedAndShownSessions();
            RecoveryOfTwoWindows();
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        Console.WriteLine("PASS the Sessions and Resources pages act on what they show; recovery serves every window");
    }

    // Inspect each destination before Show would connect it to a real host.
    private static void WindowDestinations()
    {
        var services = new AppServices();
        var windows = new List<TerminalWindow>();
        try
        {
            var owner = new TerminalWindow(diagnostic: true, WorkspaceContext.Create(), services: services);
            windows.Add(owner);
            var connections = new List<SessionController>();
            owner.PaneConnecting = connections.Add;

            var home = Destination(owner.Context.NewWindows.CreateHome());
            Require(home.Workspace.Id != owner.Workspace.Id && !home.isDiagnostic && !home.firstScreenPending &&
                home.ShowsHomeWithoutScreen && home.PaneConnecting is null, "New window did not start a separate Home.");

            var session = WorkspaceContext.Create();
            var folder = Path.GetTempPath();
            var first = Destination(owner.Context.NewWindows.Create(new(session) { OpensFirstScreen = true, Folder = folder }));
            Require(first.Workspace == session && !first.isDiagnostic && first.firstScreenPending &&
                first.FirstScreenFolder == folder && first.PaneConnecting == owner.PaneConnecting,
                "The first screen lost its session, start folder or pane connection.");

            var screen = Destination(owner.Factory.CreateForScreen().Window);
            var restore = Destination(WindowFactory.CreateForRestore(session, services).Destination);
            Require(screen.Workspace == owner.Workspace && restore.Workspace == session &&
                screen.PaneConnecting is null && restore.PaneConnecting is null && connections.Count == 0,
                "A screen move or restore changed its session or started a connection too early.");

            var pane = Destination(owner.Factory.CreateForPane().Window);
            Require(pane.Workspace == owner.Workspace && pane.WindowState == WindowState.Maximized &&
                pane.PaneConnecting == owner.PaneConnecting && connections.Count == 1 && connections[0] == pane.controller,
                "A pane move did not prepare exactly one destination connection.");
            Require(new[] { screen, pane, restore }.All(window => window.isDiagnostic && !window.firstScreenPending),
                "A destination waiting for existing terminals requested a first shell.");
            owner.OpenTerminalWindows = () => [owner, first];
            Require(owner.Seen.RecoveryWindows().SequenceEqual(new IOpenWindow[] { owner.Seen, first.Seen }),
                "Recovery ignored the caller's window inventory.");
        }
        finally
        {
            foreach (var window in windows.AsEnumerable().Reverse()) SubstituteSessionHost.Wait(window.CloseForRestoreRollbackAsync());
            SubstituteSessionHost.Wait(services.Assistant.EndAsync());
            services.Voice.Dispose();
        }

        TerminalWindow Destination(INewWindow created)
        {
            var window = ((WindowEndpoints)created).Window;
            windows.Add(window);
            Require(!window.IsVisible && window.Services == services, "The factory showed a window or switched service sets.");
            return window;
        }
    }

    private static void SessionList()
    {
        var first = new WorkspaceCatalogEntry(Guid.NewGuid(), "Alpha");
        var second = new WorkspaceCatalogEntry(Guid.NewGuid(), "Beta");
        var entries = new List<WorkspaceCatalogEntry> { first, second };
        var broken = false;
        var reader = new SessionSummaryReader(() => entries.ToArray(),
            id => broken && id == second.WorkspaceId ? throw new IOException("injected") : null);
        var live = new LiveSessions(null, new Dictionary<Guid, OpenSession>());
        TaskCompletionSource? held = null;
        var view = new WorkspaceCatalogView(first.WorkspaceId,
            async () =>
            {
                if (held is { } wait) await wait.Task;
                return live;
            },
            () => Task.CompletedTask, _ => Task.FromResult(""), (_, _) => Task.FromResult(""),
            _ => Task.FromResult(""),
            new SessionLayoutActions(_ => Task.FromResult<string?>(null), _ => Task.FromResult(""), (_, _) => [],
                _ => Task.FromResult("")),
            new SessionRecoveryActions(_ => StartBlocker.None, _ => Task.FromResult(""),
                (_, _) => Task.FromResult("")),
            Brushes.Black, Brushes.Gray, Brushes.Blue, Brushes.Gray, Brushes.White, TestApplication.Services.Titles,
            reader);
        var window = new Window { Width = 900, Height = 600, Content = view };
        try
        {
            window.Show();
            SubstituteSessionHost.Wait(view.RefreshAsync(first.WorkspaceId));
            var list = view.GetVisualDescendants().OfType<ListBox>().Single(box => box.Name == "FullSessionList");
            SubstituteSessionHost.WaitUntil(() => Heading() == "Alpha", "Alpha is not shown.");

            // A click while the list is read keeps both: the new list and the chosen row.
            held = new();
            var refresh = view.RefreshAsync();
            list.SelectedIndex = list.ItemsSource!.Cast<SessionSummary>().ToList()
                .FindIndex(session => session.Id == second.WorkspaceId);
            SubstituteSessionHost.WaitUntil(() => Heading() == "Beta", "Beta is not shown.");
            entries.Add(new(Guid.NewGuid(), "Gamma"));
            held.SetResult();
            held = null;
            SubstituteSessionHost.Wait(refresh);
            Require(list.ItemsSource!.Cast<SessionSummary>().Count() == 3, "a click during a refresh dropped the list");
            Require(list.SelectedItem is SessionSummary { Name: "Beta" } && Heading() == "Beta",
                "a refresh took the row that was clicked during it");

            list.SelectedIndex = list.ItemsSource!.Cast<SessionSummary>().ToList()
                .FindIndex(session => session.Id == first.WorkspaceId);
            SubstituteSessionHost.WaitUntil(() => Heading() == "Alpha", "Alpha is not shown again.");
            broken = true;
            list.SelectedIndex = list.ItemsSource!.Cast<SessionSummary>().ToList()
                .FindIndex(session => session.Id == second.WorkspaceId);
            SubstituteSessionHost.WaitUntil(() => view.GetVisualDescendants().OfType<TextBlock>()
                .Any(block => block.IsEffectivelyVisible && block.Text?.StartsWith("Cannot read this session.") == true),
                "The failed read is not reported.");
            Require(!view.GetVisualDescendants().OfType<Button>().Any(button => button.IsEffectivelyVisible &&
                    button.Name is "ResumeFullSession" or "RenameFullSession" or "DeleteSavedSession"),
                "the actions of the session before stay after a failed read");

            string? Heading() => view.GetVisualDescendants().OfType<TextBlock>()
                .SingleOrDefault(block => block.Name == "SessionHeading" && block.IsEffectivelyVisible)?.Text;
        }
        finally { window.Close(); }
    }

    private static void ResourceRows()
    {
        var table = new TerminalUsageTable(Brushes.Black, Brushes.Gray, Brushes.Gray);
        var other = new Button { Content = "Elsewhere" };
        var window = new Window
        {
            Width = 900, Height = 600,
            Content = new StackPanel { Children = { table, other } }
        };
        var one = Guid.NewGuid();
        var two = Guid.NewGuid();
        try
        {
            window.Show();
            var list = table.GetVisualDescendants().OfType<ListBox>().Single();
            Show(100, 10);
            Require(Order().SequenceEqual([one, two]), "the busiest row is not first");
            var item = (ListBoxItem)list.Items[0]!;
            var point = item.TranslatePoint(new Point(5, 5), window)!.Value;

            window.MouseMove(point, RawInputModifiers.None);
            Later(10, 100);
            Require(list.IsPointerOver && Order().SequenceEqual([one, two]), "rows move under the pointer");
            window.MouseMove(new Point(880, 590), RawInputModifiers.None);
            Later(10, 100);
            Require(Order().SequenceEqual([two, one]), "rows are not sorted again after the pointer left");

            // The sorted rows are placed again by the next layout.
            VisualConsistencyChecks.Flush(window);
            Require(list.Items.Cast<ListBoxItem>().All(row => row.IsVisible && row.GetVisualParent() is not null),
                "a row is gone from the screen after the sort");
            ((ListBoxItem)list.Items[0]!).Focus();
            Dispatcher.UIThread.RunJobs();
            Later(100, 10);
            Require(list.IsKeyboardFocusWithin && Order().SequenceEqual([two, one]), "rows move under the keyboard");
            other.Focus();
            Dispatcher.UIThread.RunJobs();
            Later(100, 10);
            Require(Order().SequenceEqual([one, two]), "rows are not sorted again after the focus left");
        }
        finally { window.Close(); }

        var page = new ResourcesView(Brushes.White, Brushes.Black, Brushes.Gray, Brushes.Blue, Brushes.Gray,
            Brushes.Gray);
        var shown = new Window { Width = 900, Height = 700, Content = page };
        try
        {
            shown.Show();
            page.ShowRows([Row(one, "Build shell", 5)], one);
            page.Update(new ResourceViewState(new ResourceTarget(Guid.NewGuid(), null, one, 0, false, null, 0), null,
                "cmd", null, null, null, false));
            Dispatcher.UIThread.RunJobs();
            Require(page.GetVisualDescendants().OfType<TextBlock>()
                    .Any(block => block.IsEffectivelyVisible && block.Text == "Limits · Build shell"),
                "the Limits block does not name its terminal");
        }
        finally { shown.Close(); }

        TerminalUsageRow Row(Guid id, string name, double cpu) =>
            new(id, "cmd", name, "Session, Screen 1", cpu, 1, 1, null);
        void Show(double first, double second)
        {
            table.Show([Row(one, "one", first), Row(two, "two", second)], null);
            Dispatcher.UIThread.RunJobs();
        }
        // As after the time that the order is held.
        void Later(double first, double second)
        {
            typeof(TerminalUsageTable).GetField("ordered", Members)!.SetValue(table,
                Stopwatch.GetTimestamp() - 10 * Stopwatch.Frequency);
            Show(first, second);
        }
        Guid[] Order() => ((ListBox)table.GetVisualDescendants().OfType<ListBox>().Single()).Items
            .Cast<ListBoxItem>().Select(item => (Guid)item.Tag!).ToArray();
    }

    private static void RemovedAndShownSessions()
    {
        var catalog = WorkspaceStorage.Catalog();
        var session = WorkspaceContext.Create();
        var entry = catalog.Create(session.Id, "Removed soon");
        var other = new TerminalWindow(diagnostic: true) { OpenTerminalWindows = () => [] };
        Require(catalog.DeleteSavedSession(entry), "fixture: the session is not deleted");
        Require(Rename(other, session.Id) == "This saved session was already removed." &&
            catalog.Find(session.Id) is null, "a rename created a removed session again");
        Require(Rename(other, other.Workspace.Id) == "Session renamed." && catalog.Find(other.Workspace.Id) is not null,
            "a session that a window holds is not saved by its new name");

        var shownElsewhere = WorkspaceContext.Create();
        catalog.Create(shownElsewhere.Id, "In another window");
        // Never shown: showing it would connect to a session host.
        var holder = new TerminalWindow(diagnostic: true, workspace: shownElsewhere);
        other.OpenTerminalWindows = () => [holder];
        var deleted = Invoke<Task<string>>(other, "DeleteSavedSessionAsync", shownElsewhere.Id);
        SubstituteSessionHost.Wait(deleted);
        Require(deleted.Result == "Close the session windows before deleting their saved record." &&
            catalog.Find(shownElsewhere.Id) is not null, "a session of another window was deleted");

        static string Rename(TerminalWindow window, Guid id)
        {
            var renamed = Invoke<Task<string>>(window, "RenameSavedSessionAsync", id, "New name");
            SubstituteSessionHost.Wait(renamed);
            return renamed.Result;
        }
    }

    private static void RecoveryOfTwoWindows()
    {
        using var host = new SubstituteSessionHost();
        var terminals = new SubstituteTerminals();
        var refuse = true;
        var starts = 0;
        host.Answers = async (request, reply) =>
        {
            if (!request.Op.StartsWith("create", StringComparison.Ordinal))
                return await terminals.AnswerAsync(request, reply);
            if (refuse) return reply with { Error = SessionErrorCodes.SessionLimit };
            Interlocked.Increment(ref starts);
            return reply with { Info = terminals.Add(idle: true) };
        };
        var context = WorkspaceContext.Create();
        var served = new List<SessionController>();
        var windows = new List<TerminalWindow>();
        try
        {
            windows.Add(Window());
            windows.Add(Window());
            foreach (var window in windows) End(window, terminals.Add(idle: true));
            var asking = windows[0];
            var result = Start(asking);
            Require(result.Contains("Started 0 of 2"), "a refused start: " + result);
            refuse = false;
            result = Start(asking);
            Require(result.Contains("Started 2 of 2") && starts == 2, "the second try: " + result);
        }
        finally
        {
            foreach (var window in windows)
            {
                var closed = false;
                window.Closed += (_, _) => closed = true;
                window.Close();
                SubstituteSessionHost.WaitUntil(() => closed, "A recovery window did not close.");
            }
            foreach (var controller in served) SubstituteSessionHost.Wait(controller.DisposeAsync().AsTask());
        }

        void Serve(SessionController controller)
        {
            host.Serve(controller);
            served.Add(controller);
        }

        TerminalWindow Window()
        {
            var window = new TerminalWindow(diagnostic: true, workspace: context) { Width = 900, Height = 580 };
            window.OpenTerminalWindows = () => windows;
            window.PaneConnecting = Serve;
            window.Show();
            Serve(window.Controller);
            SubstituteSessionHost.Wait(window.Controller.StartAsync());
            return window;
        }

        // Shows the terminal on a screen and lets it fail, so that its pane stays.
        void End(TerminalWindow window, SessionInfo terminal)
        {
            ConnectedFixture.Select(window, terminal.Id);
            // A refresh may be skipped while another host operation is running. Recovery needs a listed pane.
            SubstituteSessionHost.WaitUntil(() => window.Controller.Sessions.Any(item => item.Id == terminal.Id),
                "The terminal has no listed screen.");
            terminals.Exit(terminal.Id, 1);
            // The plan asks the window's own list which terminals run, and that list is not the pane's reader.
            SubstituteSessionHost.WaitUntil(() => !window.Controller.Busy, "The window's connection stays busy.");
            SubstituteSessionHost.Wait(window.Controller.RefreshListAsync());
            SubstituteSessionHost.WaitUntil(() => window.GetVisualDescendants().OfType<Button>()
                .Any(button => button.Name == "EndedStartAgain"), "The ended terminal keeps no pane.");
        }

        string Start(TerminalWindow window)
        {
            var seen = window.Notices.History.Count;
            var task = Invoke<Task<string>>(window, "StartSessionTerminalsAsync", context.Id);
            var dialogs = AlDialogHost.For(window);
            SubstituteSessionHost.WaitUntil(() => task.IsCompleted || dialogs.IsOpen, "Nothing was asked.");
            Require(dialogs.IsOpen && dialogs.Title == "Start 2 new terminals?",
                $"not one question for both windows: {dialogs.Title} " +
                string.Join(" | ", window.Notices.History.Select(notice => notice.Text)));
            dialogs.Surface!.GetVisualDescendants().OfType<Button>()
                .Single(button => WorkspaceButtonStyle.GetCaption(button.Content) == "Start terminals")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SubstituteSessionHost.Wait(task);
            Dispatcher.UIThread.RunJobs();
            return string.Join(" | ", window.Notices.History.Take(window.Notices.History.Count - seen)
                .Select(notice => notice.Text));
        }
    }

    private static T Invoke<T>(object window, string method, params object[] arguments) =>
        (T)window.GetType().GetMethod(method, Members)!.Invoke(window, arguments)!;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Session pages: " + message);
    }
}
