using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed record HomeActions(Func<Task> NewTerminal, Func<Task> OpenSessions, Func<Task> NewConnection,
    Func<Guid, Task> Open, Func<SettingsTarget, Task> Configure);

/// <summary>The controls of the Home page.</summary>
internal sealed class HomeView : ToolPage
{
    private readonly HomeActions actions;
    private readonly IBrush text;
    private readonly IBrush muted;
    private readonly IBrush accent;
    private readonly IBrush border;
    private readonly TextBlock newTerminalLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock blocker;
    private readonly StackPanel lists = new() { Spacing = 12 };

    internal Button NewTerminal { get; } = WorkspaceButtonStyle.Create();
    internal IDisposable ReadingSessions() => Activity.Begin("Reading sessions…");

    internal HomeView(HomeActions actions, Button startAgent, IBrush text, IBrush muted, IBrush accent, IBrush border)
        : base("Home", "Start something new or return to open work.", text, muted)
    {
        this.actions = actions;
        this.text = text;
        this.muted = muted;
        this.accent = accent;
        this.border = border;
        NewTerminal.Name = "HomeNewTerminal";
        NewTerminal.Content = WorkspaceButtonStyle.WithIcon(newTerminalLabel, WorkspaceIcon.Terminal);
        NewTerminal.Click += async (_, _) => await actions.NewTerminal();
        startAgent.Margin = new Thickness(0, 0, 6, 6);
        blocker = Line("", muted);
        blocker.Name = "HomeNewTerminalBlocker";
        var buttons = new WrapPanel
        {
            Children =
            {
                startAgent,
                Outline("Open session…", "HomeOpenSession", WorkspaceIcon.Sessions, actions.OpenSessions),
                Outline("New connection…", "HomeNewConnection", WorkspaceIcon.Plug, actions.NewConnection)
            }
        };
        SetBody(new StackPanel { Spacing = 12, Children = { buttons, blocker, lists } }, NewTerminal);
        ShowLaunch(false, null, null);
    }

    /// <param name="reason">Why a terminal cannot be opened, when that should be said.</param>
    internal void ShowLaunch(bool enabled, string? reason, string? pending)
    {
        NewTerminal.IsEnabled = enabled;
        blocker.Text = reason;
        blocker.IsVisible = reason is not null;
        OperationButtonState.SetLabel(NewTerminal, "New terminal", pending, newTerminalLabel);
    }

    internal void Show(HomeModel model)
    {
        lists.Children.Clear();
        if (model.Failure is not null) lists.Children.Add(Line(model.Failure, muted));
        if (model.NoSessions)
        {
            lists.Children.Add(FirstSession());
            var browse = Outline("Browse sessions", "HomeBrowseSessions", WorkspaceIcon.Sessions, actions.OpenSessions);
            lists.Children.Add(new EmptyState(WorkspaceIcon.Sessions, "No open sessions.", browse, muted));
            return;
        }
        if (model.Continue.Count > 0)
        {
            lists.Children.Add(WorkspaceStyle.SectionHeading("Continue", accent));
            foreach (var row in model.Continue) lists.Children.Add(Row(row, "HomeContinue"));
        }
        if (model.Recent.Count > 0)
        {
            lists.Children.Add(WorkspaceStyle.SectionHeading("Recent sessions", accent));
            foreach (var row in model.Recent) lists.Children.Add(Row(row, "HomeRecent"));
            var all = WorkspaceButtonStyle.CreateOutline("All sessions", text, border, "HomeAllSessions");
            all.HorizontalAlignment = HorizontalAlignment.Left;
            all.Click += async (_, _) => await actions.OpenSessions();
            lists.Children.Add(all);
        }
        if (model.HostLine is not null) lists.Children.Add(Line(model.HostLine, muted));
    }

    private Control FirstSession()
    {
        var links = new WrapPanel
        {
            Children =
            {
                Link("Choose shell…", "HomeShell", new("sessions", "sessions.shell")),
                Link("Agent accounts…", "HomeAgents", new("agents", "agents.accounts")),
                Link("Optional tools…", "HomeFeatures", new("features"))
            }
        };
        return new StackPanel
        {
            Name = "HomeFirstSession", Spacing = 6,
            Children =
            {
                WorkspaceStyle.SectionHeading("Your first terminal", accent),
                Line("1. Keep the default shell or choose another one.", text),
                Line("2. Select New terminal and try a command such as echo hello.", text),
                Line("3. Add an agent account if you want to use an AI assistant.", text),
                links
            }
        };

        Button Link(string caption, string name, SettingsTarget target)
        {
            var button = WorkspaceButtonStyle.CreateOutline(caption, text, border, name);
            button.Margin = new Thickness(0, 0, 6, 6);
            button.Click += async (_, _) => await actions.Configure(target);
            return button;
        }
    }

    private Control Row(HomeRow row, string group)
    {
        var open = WorkspaceButtonStyle.CreateOutline("Open", text, border, $"{group}_{row.Id:N}");
        AutomationProperties.SetName(open, $"Open {row.Name}");
        open.VerticalAlignment = VerticalAlignment.Center;
        open.Click += async (_, _) => await actions.Open(row.Id);
        DockPanel.SetDock(open, Dock.Right);
        var detail = row.LastUsed is null ? row.Detail : $"{row.Detail} · {row.LastUsed}";
        return new DockPanel
        {
            Children = { open, new StackPanel { Spacing = 2, Children = { Line(row.Name, text), Line(detail, muted) } } }
        };
    }

    private Button Outline(string label, string name, WorkspaceIcon icon, Func<Task> invoke)
    {
        var button = WorkspaceButtonStyle.CreateOutline(label, text, border, name);
        WorkspaceButtonStyle.SetIcon(button, icon);
        button.Margin = new Thickness(0, 0, 6, 6);
        button.Click += async (_, _) => await invoke();
        return button;
    }

    private static TextBlock Line(string value, IBrush brush) => new()
    {
        Text = value, FontSize = WorkspaceStyle.FontSize, Foreground = brush, TextWrapping = TextWrapping.Wrap
    };
}
