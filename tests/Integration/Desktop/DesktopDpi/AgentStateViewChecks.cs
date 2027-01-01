using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>Agent states on pane headers, the terminal list, tabs and the explorer in dark, light and contrast themes.</summary>
internal static class AgentStateViewChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly (string Name, ProgramState? State, ProgramBlock? Block)[] Cases =
    [
        ("none", null, null), ("working", ProgramState.Working, null),
        ("permission", ProgramState.Blocked, ProgramBlock.Permission), ("done", ProgramState.Done, null),
        ("failed", ProgramState.Error, null)
    ];

    internal static void Run(Action<Window, double> setScaling)
    {
        var source = new object();
        var sessions = Cases.Select((item, index) => new SessionInfo(Guid.NewGuid(), "pwsh", 13000 + index, 1, 1, true, false))
            .ToArray();
        SessionProgram[] programs = [.. Cases.Index().Where(item => item.Item.State is not null).Select(item =>
            new SessionProgram(sessions[item.Index].Id,
                new(item.Item.State!.Value, item.Item.Block, null, "claude", item.Index)))];
        try
        {
            foreach (var theme in new[] { TerminalTheme.Carbon, Theme("Paper"), Theme("Contrast") })
            foreach (var scale in new[] { 1.0, 2.0 })
            {
                AgentStates.Shared.Report(source, programs);
                Sheet(theme, scale, sessions, setScaling);
                Workspace(theme, scale, source, sessions, setScaling);
                AgentStates.Shared.Report(source, null);
            }
        }
        finally { AgentStates.Shared.Report(source, null); }
        Console.WriteLine("PASS agent states on headers, list, tabs and explorer in three themes at 100% and 200%");
    }

    private static TerminalTheme Theme(string name) => TerminalTheme.All.Single(theme => theme.Name == name);

    private static void Sheet(TerminalTheme theme, double scale, SessionInfo[] sessions, Action<Window, double> setScaling)
    {
        var rows = new StackPanel { Spacing = 6, Margin = new Thickness(8), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        var controllers = new List<SessionController>();
        var headers = new List<(PaneHeader Header, double Width, string Case)>();
        var brushes = new AgentStateBrushes();
        brushes.Apply(new ThemeColors(theme));
        foreach (var width in new[] { 640, 230 })
        foreach (var (name, session) in Cases.Select(item => item.Name).Zip(sessions))
        {
            var controller = new SessionController();
            controllers.Add(controller);
            SetCurrent(controller, session);
            var header = new PaneHeader(ConnectedFixture.Agents) { Width = width };
            header.SetTheme(theme);
            header.Update(controller, active: false);
            headers.Add((header, width, name));
            rows.Children.Add(header);
        }
        var presenter = new SessionOverviewPresenter(AppServices.Current.Accounts, AppServices.Current.AgentStates);
        var presented = presenter.Rows(sessions, Guid.NewGuid(), true, null, _ => null, _ => new());
        foreach (var row in presented)
            rows.Children.Add(new Border
            {
                Width = 220, Height = 44, Background = Brush.Parse(theme.Surface),
                Child = OverviewTerminalRow.Build(row, Brush.Parse(theme.Text), Brush.Parse(theme.Roles.Caption),
                    Brushes.Red, brushes, (_, _) => Task.CompletedTask)
            });
        var window = new Window { Width = 660, Height = 640, Background = Brush.Parse(theme.Background), Content = rows };
        window.Show();
        setScaling(window, scale);
        VisualConsistencyChecks.Flush(window);
        VisualConsistencyChecks.Flush(window);
        foreach (var (header, width, name) in headers)
        {
            var badge = header.GetVisualDescendants().OfType<AgentStateBadge>().Single();
            var text = badge.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault();
            if (badge.IsVisible != (name != "none") || (text is not null) != (name != "none" && width == 640) ||
                badge.IsVisible && (badge.Bounds.Width <= 0 || badge.Bounds.Right > header.Bounds.Width ||
                    string.IsNullOrEmpty(AutomationProperties.GetName(badge)) || ToolTip.GetTip(badge) is null))
                throw new InvalidOperationException($"Agent state on a {width} header: {name}, {badge.Bounds}.");
        }
        if (presented.Single(row => row.Id == sessions[2].Id).ToString()!.EndsWith("Waiting for permission") is false)
            throw new InvalidOperationException("The list does not say what the terminal waits for.");
        Capture(window, theme, scale, "agent-states");
        window.Close();
        foreach (var controller in controllers) SetCurrent(controller, null);
    }

    private static void Workspace(TerminalTheme theme, double scale, object source, SessionInfo[] sessions, Action<Window, double> setScaling)
    {
        var window = new TerminalWindow(diagnostic: true) { Width = 1100, Height = 520 };
        try
        {
            window.Show();
            VisualConsistencyChecks.SetTheme(window, theme);
            setScaling(window, scale);
            var controller = typeof(TerminalWindow).GetField("controller", Members)!.GetValue(window)!;
            typeof(SessionController).GetProperty("Sessions")!.SetValue(controller, sessions);
            // Every case gets a screen. The last one shown has no state.
            foreach (var session in sessions.Reverse())
            {
                SetCurrent((SessionController)controller, session);
                window.RefreshInventory(sessions, session, connected: true);
                VisualConsistencyChecks.Flush(window);
            }
            window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ToggleSessionOverview")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            VisualConsistencyChecks.Flush(window);
            var names = window.GetVisualDescendants().OfType<Button>().Select(AutomationProperties.GetName).OfType<string>().ToArray();
            foreach (var expected in new[] { "Working · claude", "Waiting for permission · claude", "Done · claude", "Failed · claude" })
                if (!names.Any(name => name.Contains("Screen ") && name.Contains(expected)))
                    throw new InvalidOperationException($"No screen is named '{expected}': {string.Join(" | ", names)}");
            var session0 = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name?.StartsWith("FullSessionTab_") == true);
            if (!AutomationProperties.GetName(session0)!.Contains("Waiting for permission"))
                throw new InvalidOperationException("The session tab does not show its most urgent state.");
            Button Waiting() => window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "WaitingAgents");
            var count = Waiting();
            var origin = count.TranslatePoint(default, window)!.Value;
            if (!count.IsEffectivelyVisible || origin.X < 0 || origin.X + count.Bounds.Width > window.ClientSize.Width ||
                !AutomationProperties.GetName(count)!.StartsWith("1 agent waits for you.") ||
                !AutomationProperties.GetName(count)!.Contains("Waiting for permission", StringComparison.Ordinal) ||
                AutomationProperties.GetLiveSetting(count) != AutomationLiveSetting.Polite ||
                !AutomationProperties.GetName(count)!.EndsWith("Ctrl+Shift+A"))
                throw new InvalidOperationException($"The waiting count is wrong: {AutomationProperties.GetName(count)}");
            Capture(window, theme, scale, "agent-workspace");
            var settings = (Task)typeof(TerminalWindow).GetMethod("OpenSettingsTargetAsync", Members)!
                .Invoke(window, [new SettingsTarget("terminal", "terminal.agentAttention")])!;
            settings.GetAwaiter().GetResult();
            VisualConsistencyChecks.Flush(window);
            var option = window.GetVisualDescendants().OfType<CheckBox>().Single(box => box.Name == "FlashOnAgentAttention");
            if (option.IsChecked != true || !option.IsEffectivelyVisible)
                throw new InvalidOperationException("Flashing for agents is on by default and can be found.");
            Capture(window, theme, scale, "agent-settings");
            AgentStates.Shared.Report(source, []);
            VisualConsistencyChecks.Flush(window);
            if (Waiting().IsVisible) throw new InvalidOperationException("The count stays after nothing waits.");
            SetCurrent((SessionController)controller, null);
        }
        finally { window.Close(); }
    }

    private static void SetCurrent(SessionController controller, SessionInfo? session)
    {
        var attachment = typeof(SessionController).GetField("state", Members)!.GetValue(controller)!;
        attachment.GetType().GetProperty("Current", Members | BindingFlags.Public)!.SetValue(attachment, session);
        if (session is null) return;
        // A frame of the current epoch makes this the settled writer, as after a real attach.
        attachment.GetType().GetProperty("Frame", Members | BindingFlags.Public)!.SetValue(attachment,
            new TerminalFrame(0, 80, 24, 0, 0, true, false, false, [], []));
        attachment.GetType().GetField("frameEpoch", Members)!.SetValue(attachment, session.Epoch);
    }

    private static void Capture(Window window, TerminalTheme theme, double scale, string view) =>
        VisualConsistencyChecks.Capture(window, theme, scale, view);
}
