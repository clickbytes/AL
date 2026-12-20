using Avalonia.Controls;
using Avalonia.Threading;

using AL.Desktop;

internal static class SettingsTerminalPreviewChecks
{
    internal static void Run()
    {
        var theme = TerminalTheme.Carbon;
        var appearance = DesktopFontCatalog.Installed.Resolve(theme, DesktopPreferences.Default);
        var preview = new SettingsTerminalPreview();
        var window = new Window { Width = 480, Height = 300, Content = preview.View };
        window.Show();
        try
        {
            preview.Update(appearance, theme, TerminalMetrics.DefaultFontSize, FooterItems.All, false);
            Dispatcher.UIThread.RunJobs();
            var terminal = preview.SampleTerminal;
            var frame = terminal.SearchFrame ?? throw new InvalidOperationException("Preview has no fixed sample frame.");
            if (terminal.CanWrite || frame.Runs.Length < 5 || frame.CursorVisible == false)
                throw new InvalidOperationException("Preview is not a read-only terminal sample with fixed content and cursor.");
            if (frame.Runs[2].Background != Rgb(theme.Selected) ||
                !frame.Runs.Any(run => run.Text.Contains("Warning", StringComparison.Ordinal)) ||
                !frame.Runs.Any(run => run.Text.Contains('界')) ||
                !frame.Runs.Any(run => run.Text.Contains("iii WWW", StringComparison.Ordinal)))
                throw new InvalidOperationException("Preview fixture lost selection, warning, Unicode, or ambiguous-width samples.");
            if (TerminalGrid.Cells("界").Single().Width != 2 || TerminalGrid.Cells("iW").Select(cell => cell.Width).Distinct().Count() != 1)
                throw new InvalidOperationException("Preview sample no longer exercises fixed terminal cell widths.");

            var overlay = AppearanceResolver.Resolve(theme, DesktopPreferences.Default with { ReducedEffects = false },
                DesktopFontCatalog.Installed.UiFamilies, DesktopFontCatalog.Installed.TerminalFamilies);
            preview.Update(overlay, theme, TerminalMetrics.DefaultFontSize, FooterItems.All, false);
            if (ColorOf(preview.SampleSurface.Background) != Avalonia.Media.Color.Parse(overlay.Roles.OverlayBackground))
                throw new InvalidOperationException("Full effects preview does not use the resolved overlay surface.");
            preview.Update(appearance with { ReducedEffects = true }, theme, TerminalMetrics.DefaultFontSize,
                FooterItems.All, true);
            if (ColorOf(preview.SampleSurface.Background) != Avalonia.Media.Color.Parse(theme.Surface))
                throw new InvalidOperationException("Reduced effects preview does not use the theme surface.");
            if (!preview.SampleCaption.Text!.Contains(theme.Name, StringComparison.Ordinal) ||
                !preview.SampleCaption.Text.Contains(appearance.TerminalFamily, StringComparison.Ordinal))
                throw new InvalidOperationException("Preview caption does not identify the effective theme and font.");

            preview.LiveToggle.IsChecked = false;
            if (preview.IsLive || preview.RefreshButton.IsVisible == false)
                throw new InvalidOperationException("Frozen preview must expose manual refresh.");
            var nextTheme = TerminalTheme.All.First(candidate => candidate.Name == "Arctic");
            var nextAppearance = DesktopFontCatalog.Installed.Resolve(nextTheme, DesktopPreferences.Default);
            preview.Update(nextAppearance, nextTheme, TerminalMetrics.DefaultFontSize, FooterItems.All, false);
            if (!preview.SampleCaption.Text.Contains(theme.Name, StringComparison.Ordinal))
                throw new InvalidOperationException("Frozen preview repainted before manual refresh.");
            preview.Refresh();
            if (!preview.SampleCaption.Text.Contains(nextTheme.Name, StringComparison.Ordinal))
                throw new InvalidOperationException("Manual refresh did not render the latest frozen draft.");
        }
        finally { window.Close(); }
    }

    private static Avalonia.Media.Color ColorOf(Avalonia.Media.IBrush? brush) =>
        brush is Avalonia.Media.ISolidColorBrush solid ? solid.Color : throw new InvalidOperationException("Expected a solid preview surface.");

    private static int Rgb(string color) =>
        (int)(uint)Avalonia.Media.Color.Parse(color).ToUInt32() & 0x00FFFFFF;
}
