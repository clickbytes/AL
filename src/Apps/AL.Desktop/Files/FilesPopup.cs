using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>Window furniture and sizing for the two local file lists.</summary>
internal sealed class FilesPopup : OverlaySurface
{
    private readonly FilesPalette colors;
    private readonly Button expand;
    private readonly UniformGrid functions = new() { Rows = 1, Columns = 6 };
    private readonly StackPanel terminalActions = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    private readonly FilesPlacement placement;
    private bool expanded;
    private readonly TextBlock hints = new();
    private readonly Dictionary<string, (Button Button, TextBlock Label, string Text)> commands = [];
    private readonly StackPanel options = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    private bool sideOpen;

    internal event Action? DockRequested;
    internal BusyIndicator Activity { get; }

    internal FilesPopup(FilesPalette colors, Control panels, TextBlock status, Action refresh, Action close)
    {
        this.colors = colors;
        Name = "FilesPopup";
        AutomationProperties.SetName(this, "Files");
        Background = colors.Surface;
        BorderBrush = colors.Border;
        BorderThickness = new Thickness(1);
        Padding = new Thickness(10, 4, 10, 8);
        var title = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                WorkspaceStyle.Icon(WorkspaceIcon.FolderOpen),
                new TextBlock { Text = "Files", FontWeight = FontWeight.SemiBold, FontSize = 14, Foreground = colors.Text }
            }
        };
        var reload = TitleButton("FilesRefresh", "Refresh both panels · Ctrl+R", WorkspaceIcon.Refresh);
        reload.Click += (_, _) => refresh();
        expand = TitleButton("FilesExpand", "Expand", WorkspaceIcon.Maximize);
        expand.Click += (_, _) => ToggleSize();
        var dismiss = TitleButton("FilesClose", "Close Files · Esc", WorkspaceIcon.Close);
        dismiss.Click += (_, _) => close();
        var dock = TitleButton("FilesDock", "Move active panel to right dock", WorkspaceIcon.Sidebar);
        dock.Click += (_, _) => DockRequested?.Invoke();
        var divider = new Border { Background = colors.Border, Margin = new Thickness(6, 6), Width = 1 };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 2,
            Children = { options, reload, divider, dock, expand, dismiss }
        };
        DockPanel.SetDock(title, Dock.Left);
        DockPanel.SetDock(buttons, Dock.Right);
        var grip = new DockPanel
        {
            Name = "FilesTitle", Background = Brushes.Transparent, Children = { title }
        };
        var header = new DockPanel { Margin = new Thickness(3, 0, 0, 5), Children = { buttons, grip } };
        placement = new FilesPlacement(this, grip, ToggleSize);

        hints.Foreground = colors.Muted;
        hints.VerticalAlignment = VerticalAlignment.Center;
        hints.TextTrimming = TextTrimming.CharacterEllipsis;
        status.TextWrapping = TextWrapping.NoWrap;
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        status.VerticalAlignment = VerticalAlignment.Center;
        status.PropertyChanged += (_, e) =>
        {
            if (e.Property != TextBlock.TextProperty) return;
            hints.IsVisible = string.IsNullOrEmpty(status.Text);
            ToolTip.SetTip(status, status.Text);
        };
        DockPanel.SetDock(terminalActions, Dock.Right);
        Activity = new BusyIndicator(colors.Accent, new Grid { Children = { hints, status } })
            { Name = "FilesActivity" };
        terminalActions.Margin = new Thickness(10, 0, 0, 0);
        var info = new DockPanel
        {
            Margin = new Thickness(4, 5, 0, 5),
            Children = { terminalActions, Activity }
        };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(functions, Dock.Bottom);
        DockPanel.SetDock(info, Dock.Bottom);
        Child = new DockPanel { Children = { header, functions, info, panels } };
        SizeChanged += (_, e) =>
        {
            var width = e.NewSize.Width;
            grip.IsVisible = width >= 440;
            terminalActions.IsVisible = width >= 650;
            FitActions(width);
        };
    }

    private void FitActions(double width)
    {
        var count = sideOpen ? 4 : 6;
        functions.Rows = width < (sideOpen ? 440 : 600) ? 2 : 1;
        functions.Columns = count / functions.Rows;
    }

    internal void AddOption(string name, WorkspaceIcon icon, string tip, Action run)
    {
        var button = TitleButton(name, tip, icon);
        button.Click += (_, _) => run();
        options.Children.Add(button);
    }

    internal void Update(FileActionState state, bool busy, string? following, bool preview)
    {
        if (sideOpen != preview)
        {
            sideOpen = preview;
            FitActions(Bounds.Width);
        }
        hints.Text = preview ? "Esc · Back to both folders" :
            following is null ? state.Hint : $"Following {following} · {state.Hint}";
        ToolTip.SetTip(hints, hints.Text);
        foreach (var (key, entry) in commands)
        {
            var transfer = key is "F5" or "F6";
            var reason = state.Blocker(key);
            if (transfer) entry.Button.IsVisible = !preview;
            if (preview && transfer) reason = "Close the side view to see the destination.";
            entry.Button.IsEnabled = !busy && reason is null;
            entry.Button.Opacity = entry.Button.IsEnabled ? 1 : 0.53;
            entry.Label.Text = transfer ? $"{entry.Text} {state.Arrow}" : entry.Text;
            ToolTip.SetTip(entry.Button, reason ?? (transfer ? $"{entry.Text} to {state.Destination}" : $"{entry.Text} · {key}"));
        }
    }

    private Button TitleButton(string name, string label, WorkspaceIcon icon)
    {
        var button = WorkspaceButtonStyle.Create(WorkspaceButtonSize.Compact);
        button.Width = 30;
        button.Height = 28;
        button.Padding = default;
        button.Name = name;
        button.Content = WorkspaceStyle.Icon(icon);
        button.Foreground = colors.Text;
        ToolTip.SetTip(button, label);
        AutomationProperties.SetName(button, label);
        return button;
    }

    internal void AddAction(string key, string label, Action run, bool terminal = false)
    {
        var button = WorkspaceButtonStyle.Create(WorkspaceButtonSize.Compact);
        button.Name = "FilesAction" + key.Replace("+", "");
        AutomationProperties.SetName(button, $"{key} {label}");
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.Background = Brushes.Transparent;
        button.Padding = new Thickness(4, 0);
        button.Height = terminal ? 24 : 28;
        var shortcut = new TextBlock
        {
            Text = key, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center,
            Foreground = colors.Accent
        };
        var caption = new TextBlock { Text = label, Foreground = colors.Text, VerticalAlignment = VerticalAlignment.Center };
        commands.Add(key, (button, caption, label));
        button.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 7, Children = { shortcut, caption }
        };
        button.Click += (_, _) => run();
        if (terminal) terminalActions.Children.Add(button);
        else functions.Children.Add(button);
    }

    private void ToggleSize()
    {
        expanded = !expanded;
        var label = expanded ? "Restore size" : "Expand";
        expand.Content = WorkspaceStyle.Icon(expanded ? WorkspaceIcon.Restore : WorkspaceIcon.Maximize);
        AutomationProperties.SetName(expand, label);
        ToolTip.SetTip(expand, label);
        placement.Fit(expanded);
        if (Parent is FilesView view) view.FocusPanel();
    }

    internal void Fit() => placement.Fit(expanded);
}
