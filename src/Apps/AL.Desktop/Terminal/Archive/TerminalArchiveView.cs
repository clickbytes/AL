using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal static class TerminalArchiveView
{
    internal static void Show(Window owner, WindowTheme theme, ThemeBrushes brushes, ArchivedTerminal archive)
    {
        var view = new AlWindow
        {
            Title = "Kept text · Read-only", Width = 780, Height = 470, Background = brushes.Surface,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, RequestedThemeVariant = owner.RequestedThemeVariant
        };
        var title = WorkspaceStyle.Label($"Kept {archive.Created.LocalDateTime:g} · expires {archive.Created.AddDays(1).LocalDateTime:g}", brushes.Muted);
        title.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(title, Dock.Top);
        var body = new DockPanel
        {
            Margin = new Thickness(16), Children = { title, new TextBox
            {
                Name = "ArchiveText", IsReadOnly = true, AcceptsReturn = true, Text = archive.Text,
                FontFamily = new FontFamily(theme.Appearance?.TerminalFamily ?? "Consolas"),
                TextWrapping = TextWrapping.Wrap, Foreground = brushes.Text
            } }
        };
        view.Content = view.WithTitleBar(body, brushes.Surface, brushes.Text, brushes.Muted, brushes.Border);
        view.Show(owner);
    }
}
