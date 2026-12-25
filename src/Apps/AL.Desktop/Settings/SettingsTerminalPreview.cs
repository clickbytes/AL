using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>A deterministic, read-only terminal sample for the settings workbench.</summary>
internal sealed class SettingsTerminalPreview
{
    private readonly TerminalView terminal = new() { CanWrite = false, MinHeight = 126 };
    private readonly Border surface = new() { ClipToBounds = true };
    private readonly TextBlock themeName = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock footer = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private sealed record Sample(ResolvedAppearance Appearance, TerminalTheme Theme, int Size, FooterItems Hidden, bool Reduced,
        CursorShape Cursor);
    private Sample? rendered;
    private readonly TextBlock tabTitle = new() { Text = "Build  /  Shell", Padding = new Thickness(8, 4) };
    private readonly TextBlock command = new() { Text = "›  Open workspace", Padding = new Thickness(8, 4) };
    private readonly OverlaySurface overlay = new()
    {
        Name = "SettingsEffectsSample", Margin = new Thickness(14), Padding = new Thickness(8),
        BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center, IsVisible = false, IsHitTestVisible = false
    };

    internal Control View { get; }
    internal TerminalView SampleTerminal => terminal;
    internal Border SampleSurface => surface;
    internal TextBlock SampleCaption => themeName;

    internal SettingsTerminalPreview()
    {
        AutomationProperties.SetName(terminal, "Read-only terminal appearance sample");
        var tab = new Border { Child = tabTitle };
        DockPanel.SetDock(tab, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        overlay.Child = command;
        surface.Child = new DockPanel { Children = { tab, footer, new Grid { Children = { terminal, overlay } } } };

        View = new StackPanel
        {
            Spacing = 6,
            Children = { themeName, surface }
        };
    }

    internal void ShowEffectsSample(bool visible) => overlay.IsVisible = visible;

    internal void Update(ResolvedAppearance appearance, TerminalTheme theme, int textSize,
        FooterItems hidden, bool reducedEffects, CursorShape cursor = CursorShape.Bar)
    {
        var sample = new Sample(appearance, theme, textSize, hidden, reducedEffects, cursor);
        if (sample == rendered) return;
        if (rendered?.Theme != theme)
        {
            terminal.ColorTheme = theme;
            terminal.Show(CreateSampleFrame(theme));
        }
        terminal.CursorPreference = new(cursor, false, reducedEffects);
        terminal.SetFontFamily(appearance.TerminalFamily);
        terminal.TerminalFontSize = textSize;
        themeName.Text = $"{theme.Name} · {appearance.TerminalFamily} · {textSize}";
        themeName.Foreground = tabTitle.Foreground = command.Foreground = Brush.Parse(appearance.Roles.Text);
        themeName.FontFamily = tabTitle.FontFamily = command.FontFamily = footer.FontFamily = new FontFamily(appearance.UiFamily);
        tabTitle.Background = command.Background = Brush.Parse(theme.Selected);
        overlay.Background = Brush.Parse(appearance.Roles.OverlayBackground);
        overlay.BorderBrush = Brush.Parse(appearance.Roles.OverlayBorder);
        overlay.SetElevation(appearance);
        surface.Background = Brush.Parse(reducedEffects ? theme.Surface : appearance.Roles.OverlayBackground);
        surface.BorderBrush = Brush.Parse(theme.Border);
        surface.BorderThickness = new Thickness(1);
        UpdateFooter(theme, hidden);
        rendered = sample;
    }

    private void UpdateFooter(TerminalTheme theme, FooterItems hidden)
    {
        footer.Padding = new Thickness(9, 5);
        footer.Background = Brush.Parse(theme.Surface);
        footer.Foreground = Brush.Parse(theme.Muted);
        footer.Text = string.Join("   ", new[]
        {
            hidden.HasFlag(FooterItems.Folder) ? null : "E:\\AL\\sample",
            hidden.HasFlag(FooterItems.Git) ? null : "main*",
            hidden.HasFlag(FooterItems.Cpu) ? null : "CPU 12%",
            hidden.HasFlag(FooterItems.Memory) ? null : "MEM 384 MB"
        }.Where(value => value is not null));
    }

    private static TerminalFrame CreateSampleFrame(TerminalTheme theme) => new(
        Offset: 1,
        Columns: 45,
        Rows: 6,
        CursorColumn: 22,
        CursorRow: 5,
        CursorVisible: true,
        Alternate: false,
        Gap: false,
        Runs:
        [
            new(0, 0, "PS E:\\AL> status --sample", Rgb(theme.Text), Rgb(theme.Background)),
            new(1, 0, "Ready  Unicode: caf\u00e9 \u754c", Rgb(theme.Text), Rgb(theme.Background)),
            new(2, 0, "Selection example", Rgb(theme.Text), Rgb(theme.Selected)),
            new(3, 0, "Warning: preview data only", Rgb(theme.Accent), Rgb(theme.Background)),
            new(4, 0, "mono: iii WWW  0O 1l|  e\u0301", Rgb(theme.Muted), Rgb(theme.Background))
        ],
        History: []);

    private static int Rgb(string color) =>
        (int)(uint)Avalonia.Media.Color.Parse(color).ToUInt32() & 0x00FFFFFF;
}
