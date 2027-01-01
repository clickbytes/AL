using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed record ThemedCommands(CommandPalette Palette, CommandsPanel Console, Action RestoreFocus);
internal sealed record ThemeSurfaces(Action<TerminalTheme> Connections, Action<ResolvedAppearance> Overlays,
    Action<TerminalTheme, ThemeColors> Workspace, Button LaunchButton);

/// <summary>Applies previews and saved colours in the same order. Tabs see the final pane theme.</summary>
internal sealed class ThemeApplication(Window owner, WindowTheme state, ThemeBrushes brushes, IPanes panes,
    TerminalView empty, TabCpuMonitor cpu, IRedraw redraw, ThemedCommands commands, ThemeSurfaces surfaces)
{
    internal void Initialize()
    {
        owner.Resources["SliderThumbBackground"] = brushes.Accent;
        owner.Resources["SliderThumbBackgroundPointerOver"] = brushes.Text;
        owner.Resources["SliderThumbBackgroundPressed"] = brushes.Accent;
        owner.Resources["SliderThumbCornerRadius"] = new CornerRadius(0);
        owner.Resources["SliderHorizontalThumbWidth"] = 6d;
        owner.Resources["SliderHorizontalThumbHeight"] = 14d;
        owner.Resources["SliderTrackFill"] = brushes.Border;
        owner.Resources["SliderTrackValueFill"] = brushes.Border;
        owner.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(0, 0, 0, 1);
        commands.Palette.SetColors(brushes.Surface, brushes.Border, brushes.Text, brushes.Accent, brushes.Selected);
        commands.Console.SetColors(brushes.Surface, brushes.Border, brushes.Text, brushes.Accent);
        commands.Console.Dismissed += commands.RestoreFocus;
    }

    internal void Apply(TerminalTheme theme, DesktopPreferences preferences)
    {
        var appearance = DesktopFontCatalog.Installed.Resolve(theme, preferences);
        if (state.Appearance?.UiFamily != appearance.UiFamily)
            owner.FontFamily = new FontFamily(appearance.UiFamily);
        if (state.Appearance?.TerminalFamily != appearance.TerminalFamily)
        {
            foreach (var pane in panes.Views.Values) pane.SetFontFamily(appearance.TerminalFamily);
        }
        state.Show(theme, appearance);
        PopupChrome.Current = appearance;
        var colors = new ThemeColors(theme);
        commands.Palette.ApplyTheme(colors);
        surfaces.Connections(theme);
        commands.Palette.ApplyAppearance(appearance);
        surfaces.Overlays(appearance);
        commands.Console.ApplyAppearance(appearance);
        if (owner.Content is AlDialogHost host)
        {
            host.ApplyTheme(theme);
            host.ApplyAppearance(appearance);
        }
        brushes.Apply(theme, appearance);
        owner.Background = brushes.Background;
        surfaces.Workspace(theme, colors);
        WorkspaceButtonStyle.ApplyTheme(surfaces.LaunchButton, WorkspaceButtonVariant.Primary, colors, brushes.Border.Color, brushes.Alert.Color);
        empty.ColorTheme = theme;
        foreach (var pane in panes.Views.Values) pane.SetTheme(theme);
        foreach (var meter in cpu.Sessions.Values.Concat(cpu.Screens.Values))
            meter.ApplyAppearance(appearance);
        if (owner.IsVisible) redraw.Sessions();
        redraw.ScreenTabs();
        state.RaiseApplied();
    }
}
