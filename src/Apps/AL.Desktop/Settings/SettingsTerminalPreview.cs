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
    private readonly CheckBox liveToggle = new() { Content = "Live preview", IsChecked = true };
    private sealed record Sample(ResolvedAppearance Appearance, TerminalTheme Theme, int Size, FooterItems Hidden, bool Reduced);
    private Sample? latest;
    private Sample? rendered;
    private readonly TextBlock tabTitle = new() { Text = "Build  /  Shell", Padding = new Thickness(8, 4) };
    private readonly TextBlock command = new() { Text = "›  Open workspace", Padding = new Thickness(8, 4) };
    private readonly OverlaySurface overlay = new()
    {
        Name = "SettingsEffectsSample", Margin = new Thickness(14), Padding = new Thickness(8),
        BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center, IsVisible = false, IsHitTestVisible = false
    };
    private readonly Button refresh = new() { Content = "Refresh preview", Padding = new Thickness(9, 4) };

    internal Control View { get; }
    internal bool IsLive => liveToggle.IsChecked == true;
    internal CheckBox LiveToggle => liveToggle;
    internal Button RefreshButton => refresh;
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

        AutomationProperties.SetName(refresh, "Refresh frozen terminal preview");
        refresh.Click += (_, _) => Refresh();
        liveToggle.IsCheckedChanged += (_, _) =>
        {
            refresh.IsVisible = !IsLive;
            if (IsLive) Refresh();
        };
        refresh.IsVisible = false;
        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { liveToggle, refresh }
        };
        View = new StackPanel
        {
            Spacing = 6,
            Children = { themeName, surface, controls }
        };
    }

    internal void ShowEffectsSample(bool visible) => overlay.IsVisible = visible;

    internal void Update(ResolvedAppearance appearance, TerminalTheme theme, int textSize,
        FooterItems hidden, bool reducedEffects)
    {
        latest = new(appearance, theme, textSize, hidden, reducedEffects);
        if (IsLive) Refresh();
    }

    internal void Reset(ResolvedAppearance appearance, TerminalTheme theme, int textSize,
        FooterItems hidden, bool reducedEffects)
    {
        latest = new(appearance, theme, textSize, hidden, reducedEffects);
        Refresh();
    }

    internal void Refresh()
    {
        if (latest is not { } sample || sample == rendered) return;
        var (appearance, theme, size, hidden, reduced) = sample;
        if (rendered?.Theme != theme)
        {
            terminal.ColorTheme = theme;
            terminal.Show(CreateSampleFrame(theme));
        }
        terminal.SetFontFamily(appearance.TerminalFamily);
        terminal.TerminalFontSize = size;
        themeName.Text = $"{theme.Name} · {appearance.TerminalFamily} · {size} DIP";
        themeName.Foreground = tabTitle.Foreground = command.Foreground = Brush.Parse(appearance.Roles.Text);
        themeName.FontFamily = tabTitle.FontFamily = command.FontFamily = footer.FontFamily = new FontFamily(appearance.UiFamily);
        tabTitle.Background = command.Background = Brush.Parse(theme.Selected);
        overlay.Background = Brush.Parse(appearance.Roles.OverlayBackground);
        overlay.BorderBrush = Brush.Parse(appearance.Roles.OverlayBorder);
        overlay.SetElevation(appearance);
        surface.Background = Brush.Parse(reduced ? theme.Surface : appearance.Roles.OverlayBackground);
        surface.BorderBrush = Brush.Parse(theme.Border);
        surface.BorderThickness = new Thickness(1);
        WorkspaceStyle.OutlineAction(refresh, Brush.Parse(appearance.Roles.Text), Brush.Parse(theme.Border));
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
