using System.Diagnostics;
using System.Reflection;
using AL.Agents;
using AL.Desktop;
using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>The agent history page with many runs, long names, no run and a narrow window, then in the real window.</summary>
internal static class AgentHistoryViewChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run(Action<Window, double> setScaling)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        try
        {
            foreach (var theme in new[] { TerminalTheme.Carbon, Theme("Paper"), Theme("Contrast") })
            foreach (var scale in new[] { 1.0, 2.0 })
                Page(theme, scale, setScaling);
            Window(setScaling);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        Console.WriteLine("PASS agent history with 500 runs, long names, no run, a narrow window and deletion");
    }

    private static TerminalTheme Theme(string name) => TerminalTheme.All.Single(theme => theme.Name == name);

    private static void Page(TerminalTheme theme, double scale, Action<Window, double> setScaling)
    {
        var profile = new AgentProfile(Guid.NewGuid(), "Contoso delivery account with a very long name 0123456789 abcdef",
            "claude", new ConfigDirectoryAccount(@"C:\fixture\claude"));
        var project = new WorkspaceProject(Guid.NewGuid(), "A project with an equally long name that must be trimmed", null);
        var now = DateTimeOffset.Now;
        const string folder = @"C:\code\a-rather-long-folder-name-without-any-space-at-all-0123456789\another-long-segment-of-the-path";
        const string conversation = "1a2b3c4d-aaaa-4aaa-8aaa-111111111111";
        var runs = Enumerable.Range(0, 500).Select(index => new AgentRun(Guid.NewGuid(), "claude",
            index % 7 == 3 ? Guid.NewGuid() : profile.Id, folder, 1, 1, now.AddHours(-index),
            index == 1 ? [] : [new(index == 0 ? conversation : Guid.NewGuid().ToString("D"), now.AddHours(-index), now.AddHours(-index)),
                new(Guid.NewGuid().ToString("D"), now.AddHours(-index), now.AddHours(-index).AddMinutes(30))],
            Ended: index == 4 ? null : now.AddHours(-index).AddMinutes(40), End: index == 4 ? null : AgentRunEnd.Exited)).ToArray();
        var data = new AgentHistoryData(runs, [profile], new([project], new Dictionary<Guid, Guid>()),
            new Dictionary<Guid, Guid>(), new Dictionary<Guid, string> { [project.Id] = folder },
            new HashSet<Guid> { runs[4].Id }, new HashSet<Guid>(), new HashSet<string>(StringComparer.OrdinalIgnoreCase) { folder });
        var resumed = new List<(Guid Run, string Conversation, bool Ask)>();
        var deleted = new List<Guid>();
        var view = new AgentHistoryView(Brush.Parse(theme.Text), Brush.Parse(theme.Roles.Caption), Brush.Parse(theme.Accent),
            Brush.Parse(theme.Border), Brush.Parse(theme.Background))
        {
            Load = () => Task.FromResult(data),
            Resume = (row, chosen, ask) => { resumed.Add((row.Id, chosen.Id, ask)); return Task.FromResult(""); },
            Delete = ids => { deleted.AddRange(ids); return Task.FromResult(""); }
        };
        var window = new Window { Width = 740, Height = 440, Background = Brush.Parse(theme.Background), Content = view };
        window.Show();
        setScaling(window, scale);
        view.RefreshAsync().GetAwaiter().GetResult();
        VisualConsistencyChecks.Flush(window);
        VisualConsistencyChecks.Flush(window);
        var list = Find<ListBox>(window, "AgentHistoryList");
        Check(list.ItemCount == 500 && ((AgentHistoryRow)list.Items[0]!).Id == runs[4].Id, "500 runs, the live one first");
        Check(list.GetVisualDescendants().OfType<ListBoxItem>().Count() < 60, "only visible rows are built");
        Check(Find<Button>(window, "GoToRunTerminal").IsEffectivelyVisible, "a live run offers its terminal");
        InBounds(window, "AgentHistoryList", "AgentHistoryProject", "RefreshAgentHistory", "DeleteEndedRuns", "GoToRunTerminal");
        VisualConsistencyChecks.Capture(window, theme, scale, "agent-history-live");

        // A run with two conversations in a folder that is gone.
        list.SelectedItem = list.Items.Cast<AgentHistoryRow>().Single(row => row.Id == runs[0].Id);
        VisualConsistencyChecks.Flush(window);
        var buttons = window.GetVisualDescendants().OfType<Button>().Where(button => button.Name == "ResumeRunConversation").ToArray();
        Check(buttons.Length == 2 && Find<TextBlock>(window, "AgentHistoryNote").Text!.Contains("Choose another folder"),
            "each conversation is offered and the missing folder explained");
        buttons[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(resumed.SequenceEqual([(runs[0].Id, conversation, true)]), "the chosen conversation is resumed in another folder");
        InBounds(window, "ResumeRunConversation");
        VisualConsistencyChecks.Capture(window, theme, scale, "agent-history-resume");

        list.SelectedItem = list.Items.Cast<AgentHistoryRow>().Single(row => row.Id == runs[1].Id);
        VisualConsistencyChecks.Flush(window);
        Check(Find<TextBlock>(window, "AgentHistoryNote").Text == "No message was sent" &&
            window.GetVisualDescendants().OfType<Button>().All(button => button.Name != "ResumeRunConversation"), "no message");

        view.SetProject(project.Id);
        VisualConsistencyChecks.Flush(window);
        var bar = Find<WrapPanel>(window, "AgentHistoryFolder");
        Check(bar.IsVisible && bar.GetVisualDescendants().OfType<TextBlock>().Any(item => item.Text == "This folder is missing"),
            "a missing project folder is said and can be changed");
        InBounds(window, "ChangeProjectFolder");
        VisualConsistencyChecks.Capture(window, theme, scale, "agent-history-project");

        view.SetProject(null);
        VisualConsistencyChecks.Flush(window);
        Find<Button>(window, "DeleteEndedRuns").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        VisualConsistencyChecks.Flush(window);
        Check(deleted.Count == 499 && !deleted.Contains(runs[4].Id), "all ended runs and only those are deleted");

        data = data with { Runs = [] };
        view.RefreshAsync().GetAwaiter().GetResult();
        VisualConsistencyChecks.Flush(window);
        Check(list.ItemCount == 0 && !Find<Button>(window, "DeleteEndedRuns").IsEnabled &&
            window.GetVisualDescendants().OfType<TextBlock>().Any(item => item.Text == "No agent runs are recorded."), "empty");
        VisualConsistencyChecks.Capture(window, theme, scale, "agent-history-empty");
        window.Close();
    }

    // The real window reads the store of this run, which is isolated, and deletes after a confirmation.
    private static void Window(Action<Window, double> setScaling)
    {
        var file = AgentProfileLocation.Resolve();
        if (!file.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The history page test requires an isolated profile file.");
        var store = AgentRunStore.OpenDefault();
        var runs = Enumerable.Range(0, 500).Select(index => new AgentRun(Guid.NewGuid(), "claude", Guid.NewGuid(),
            Path.GetTempPath(), 1, 1, DateTimeOffset.Now.AddMinutes(-index), [], Ended: DateTimeOffset.Now.AddMinutes(-index),
            End: AgentRunEnd.Exited)).ToArray();
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 580 };
        try
        {
            foreach (var run in runs) store.Save(run);
            window.Show();
            setScaling(window, 1);
            Find<Button>(window, "ToggleSessionOverview").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            VisualConsistencyChecks.Flush(window);
            Find<Button>(window, "OverviewAgentHistory").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var list = (ListBox?)null;
            Until(window, () => (list = window.GetVisualDescendants().OfType<ListBox>()
                .SingleOrDefault(item => item.Name == "AgentHistoryList"))?.ItemCount == 500);
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "agent-history-window");
            var first = ((AgentHistoryRow)list!.Items[0]!).Id;
            Find<Button>(window, "DeleteRun").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var dialog = AlDialogHost.For(window);
            Until(window, () => dialog.Surface is not null);
            Check(store.List().Count == 500, "nothing is deleted before the confirmation");
            dialog.Surface!.GetVisualDescendants().OfType<Button>().Single(button => button.Content as string == "Delete record")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Until(window, () => list.ItemCount == 499);
            Check(store.List().All(run => run.Id != first), "the confirmed record is deleted");
        }
        finally
        {
            window.Close();
            store.Delete(runs.Select(run => run.Id));
        }
    }

    private static void Until(Window window, Func<bool> done)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            VisualConsistencyChecks.Flush(window);
            if (done()) return;
            if (watch.Elapsed > TimeSpan.FromSeconds(30)) throw new TimeoutException("The history page did not settle.");
            Thread.Sleep(10);
        }
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().First(control => control.Name == name);

    private static void InBounds(Window window, params string[] names)
    {
        foreach (var name in names)
        {
            var control = window.GetVisualDescendants().OfType<Control>().First(item => item.Name == name);
            var origin = control.TranslatePoint(default, window)!.Value;
            Check(control.Bounds.Width > 0 && origin.X >= 0 && origin.Y >= 0 &&
                origin.X + control.Bounds.Width <= window.ClientSize.Width + 1 &&
                origin.Y + control.Bounds.Height <= window.ClientSize.Height + 1,
                $"{name} is clipped: {origin} {control.Bounds}");
        }
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException($"Agent history page: {message}");
    }
}
