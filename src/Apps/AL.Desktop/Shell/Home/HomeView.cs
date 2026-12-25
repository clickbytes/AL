using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed record HomeActions(Func<Task> NewTerminal, Func<Task> OpenSessions, Func<Task> NewConnection,
    Func<Guid, Task> Open);

/// <summary>The controls of the Home page.</summary>
internal sealed class HomeView : ScrollViewer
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

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    internal HomeView(HomeActions actions, Button startAgent, IBrush text, IBrush muted, IBrush accent, IBrush border)
    {
        this.actions = actions;
        this.text = text;
        this.muted = muted;
        this.accent = accent;
        this.border = border;
        NewTerminal.Name = "HomeNewTerminal";
        NewTerminal.Content = WorkspaceButtonStyle.WithIcon(newTerminalLabel, WorkspaceIcon.Terminal);
        NewTerminal.Margin = new Thickness(0, 0, 6, 6);
        ToolTip.SetTip(NewTerminal, "Open the default shell in a new screen · Ctrl+Shift+T");
        NewTerminal.Click += async (_, _) => await actions.NewTerminal();
        startAgent.Margin = new Thickness(0, 0, 6, 6);
        blocker = Line("", muted);
        blocker.Name = "HomeNewTerminalBlocker";
        var buttons = new WrapPanel
        {
            Children =
            {
                NewTerminal, startAgent,
                Outline("Open session…", "HomeOpenSession", WorkspaceIcon.Sessions, actions.OpenSessions),
                Outline("New connection…", "HomeNewConnection", WorkspaceIcon.Plug, actions.NewConnection)
            }
        };
        var heading = Line("Home", text);
        heading.FontSize = 24;
        heading.FontWeight = FontWeight.SemiBold;
        Content = new StackPanel
        {
            MaxWidth = 960,
            Margin = new Thickness(24, 10, 24, 24),
            Spacing = 12,
            Children = { heading, Line("Start a terminal or continue saved work.", muted), buttons, blocker, lists }
        };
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
            lists.Children.Add(Line("No saved sessions yet.", muted));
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
