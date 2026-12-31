using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed record FilesPalette(IBrush Text, IBrush Muted, IBrush Accent, IBrush Border,
    IBrush Surface, IBrush Background, IBrush Selected);

/// <summary>Window furniture and sizing for the two local file lists.</summary>
internal sealed class FilesPopup : OverlaySurface
{
    private readonly FilesPalette colors;
    private readonly Button expand;
    private readonly UniformGrid functions = new() { Rows = 1, Columns = 6 };
    private readonly StackPanel terminalActions = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    private readonly FilesPlacement placement;
    private bool expanded;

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
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { reload, dock, expand, dismiss } };
        DockPanel.SetDock(title, Dock.Left);
        DockPanel.SetDock(buttons, Dock.Right);
        var grip = new DockPanel
        {
            Name = "FilesTitle", Background = Brushes.Transparent, Children = { title, stripes }
        };
        var header = new DockPanel { Margin = new Thickness(2, 0, 0, 4), Children = { buttons, grip } };
        placement = new FilesPlacement(this, grip, ToggleSize);

        var hints = new TextBlock
        {
            Foreground = colors.Muted,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
        };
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
        var info = new DockPanel
        {
            Margin = new Thickness(4, 5, 0, 5),
            Children = { terminalActions, Activity }
        };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(functions, Dock.Bottom);
        DockPanel.SetDock(info, Dock.Bottom);
        Child = new DockPanel { Children = { header, functions, info, panels } };
        SizeChanged += (_, e) => hints.Text = e.NewSize.Width < 790
            ? "Shift+F10  Actions" : "Tab  Switch    Space  Mark    Shift+F10  Actions";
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
            Padding = new Thickness(terminal ? 0 : 7, 0),
            Child = new TextBlock
            {
                Text = key, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center,
                Foreground = terminal ? colors.Accent : colors.Background
            }
        };
        button.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 7,
            Children = { shortcut, new TextBlock { Text = label, Foreground = colors.Text, VerticalAlignment = VerticalAlignment.Center } }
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
