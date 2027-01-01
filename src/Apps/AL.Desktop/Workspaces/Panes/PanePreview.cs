using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>A read-only picture of the terminal of a pane, beside it. It follows what the terminal prints.</summary>
internal sealed class PanePreview
{
    private readonly Grid layer;
    private readonly TerminalView terminal = new() { Focusable = false, IsHitTestVisible = false };
    private readonly TextBlock label = new()
    {
        Text = "Read-only preview", FontSize = 12, Margin = new Thickness(12, 4)
    };
    private readonly Border panel = new() { BorderThickness = new Thickness(1, 0, 0, 0) };
    private TerminalFrame? displayed;

    /// <param name="layer">Where the terminal of the pane is; the picture takes its right half.</param>
    internal PanePreview(Grid layer, TerminalTheme theme, string? fontFamily)
    {
        this.layer = layer;
        DockPanel.SetDock(label, Dock.Top);
        panel.Child = new DockPanel { Children = { label, terminal } };
        Grid.SetColumn(panel, 1);
        layer.ColumnDefinitions = new ColumnDefinitions("*,*");
        layer.Children.Add(panel);
        if (fontFamily is not null) terminal.SetFontFamily(fontFamily);
        SetTheme(theme);
    }

    internal void Show(int fontSize, TerminalFrame? frame)
    {
        terminal.TerminalFontSize = fontSize;
        if (ReferenceEquals(displayed, frame)) return;
        displayed = frame;
        terminal.Show(frame);
    }

    internal void SetTheme(TerminalTheme theme)
    {
        terminal.ColorTheme = theme;
        label.Foreground = Brush.Parse(theme.Muted);
        panel.BorderBrush = Brush.Parse(theme.Border);
    }

    internal void SetFontFamily(string family) => terminal.SetFontFamily(family);

    internal void Remove()
    {
        layer.Children.Remove(panel);
        layer.ColumnDefinitions.Clear();
    }
}
