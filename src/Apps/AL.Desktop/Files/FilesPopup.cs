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
    private readonly StackPanel options = new() { Orientation = Orientation.Horizontal, Spacing = 5 };
    private readonly Dictionary<Button, string> optionLabels = [];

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
                new TextBlock { Text = "Files", FontWeight = FontWeight.SemiBold, FontSize = 15, Foreground = colors.Text }
            }
        };
        var stripes = new StackPanel { Spacing = 2, Margin = new Thickness(14, 0), VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < 3; i++) stripes.Children.Add(new Border { Background = colors.Border, Height = 1 });

        var reload = TitleButton("FilesRefresh", "Refresh both panels · Ctrl+R", WorkspaceIcon.Refresh);
        reload.Click += (_, _) => refresh();
        expand = TitleButton("FilesExpand", "Expand", WorkspaceIcon.Maximize);
        expand.Click += (_, _) => ToggleSize();
        var dismiss = TitleButton("FilesClose", "Close Files · Esc", WorkspaceIcon.Close);
        dismiss.Content = WorkspaceButtonStyle.WithIcon(new TextBlock { Text = "Esc", Foreground = colors.Muted }, WorkspaceIcon.Close);
        dismiss.Click += (_, _) => close();
        var dock = TitleButton("FilesDock", "Move active panel to right dock", WorkspaceIcon.Sidebar);
        dock.Click += (_, _) => DockRequested?.Invoke();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { options, reload, dock, expand, dismiss } };
        DockPanel.SetDock(title, Dock.Left);
        DockPanel.SetDock(buttons, Dock.Right);
        var grip = new DockPanel
        {
            Name = "FilesTitle", Background = Brushes.Transparent, Children = { title, stripes }
        };
        var header = new DockPanel { Margin = new Thickness(2, 0, 0, 4), Children = { buttons, grip } };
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
            foreach (var (button, label) in optionLabels)
                if (button.Content is TextBlock caption)
                    caption.Text = width < 820 ? label.Split(' ')[0] : label;
            grip.IsVisible = width >= 585;
            terminalActions.IsVisible = width >= 650;
            functions.Columns = width < 660 ? 3 : 6;
            functions.Rows = width < 660 ? 2 : 1;
        };
    }

    internal void AddOption(string name, string label, string tip, Action run)
    {
        var caption = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        var button = WorkspaceButtonStyle.CreateOutline(caption, colors.Text, colors.Border, name);
        button.Padding = new Thickness(7, 0);
        button.Height = 26;
        button.BorderThickness = new Thickness(1, 1, 1, 2);
        AutomationProperties.SetName(button, tip);
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => run();
        optionLabels.Add(button, label);
        options.Children.Add(button);
    }

    internal void Update(FileActionState state, bool busy, string? following, bool preview)
    {
        hints.Text = preview ? "Esc · Back to both folders" :
            following is null ? state.Hint : $"Following {following} · {state.Hint}";
        ToolTip.SetTip(hints, hints.Text);
        foreach (var (key, entry) in commands)
        {
            var transfer = key is "F5" or "F6";
            var reason = state.Blocker(key);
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
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        button.Background = terminal ? Brushes.Transparent : colors.Background;
        button.Padding = new Thickness(terminal ? 4 : 0, 0, 4, 0);
        button.Height = terminal ? 24 : 28;
        var shortcut = new Border
        {
            Background = terminal ? Brushes.Transparent : colors.Accent,
            Padding = new Thickness(terminal ? 0 : 4, 0),
            Child = new TextBlock
            {
                Text = key, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center,
                Foreground = terminal ? colors.Accent : colors.Background
            }
        };
        var caption = new TextBlock { Text = label, Foreground = colors.Text, VerticalAlignment = VerticalAlignment.Center };
        commands.Add(key, (button, caption, label));
        if (!terminal)
        {
            button.BorderBrush = colors.Border;
            button.BorderThickness = new Thickness(1, 1, 1, 2);
            button.Margin = new Thickness(1, 0);
        }
        button.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4, Children = { shortcut, caption }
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
