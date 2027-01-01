using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed class DeveloperBindings(TerminalWindow ui)
{
    internal bool devAttached;
    internal DevParts? devParts;

    private DevParts Dev => devParts ??= new(ui.Context, ui.dev, ui.PaneUi.noTerminal, ui.parts.Terminals.Cpu.Samples,
        message => ui.statusBar.Activity.Begin(message, animate: false), new(ui),
        new(DevSplitAsync, (pane, screen) => ui.PaneUi.RemovePaneAsync(pane, screen)),
        new(() => ui.AppearanceUi.appearancePreferences, value => ui.AppearanceUi.appearancePreferences = value, ui.AppearanceUi.ApplyTheme, SaveDevScreenshotAsync),
        new(() => (ui.RenderScaling, (int)ui.Bounds.Width, (int)ui.Bounds.Height), CopyDevTextAsync, OpenDevPalette));
    internal IEnumerable<WorkspaceCommand> DevCommands() => Dev.Palette.Commands();
    internal IReadOnlyList<DevTerminal> DevScreenTerminals() => Dev.Terminals.Screen();
    internal DevTerminal DevFocusedTerminal() => Dev.Terminals.Focused();

    internal void DevKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || devParts?.Themes.Running != true) return;
        devParts.Themes.Stop();
        e.Handled = true;
    }

    private Task<Pane?> DevSplitAsync(Action<Pane> installed)
    {
        var shell = ui.Context.Defaults.ShellFrom(ui.controller.Shells);
        if (ui.PaneUi.CaptureSplit(WorkspaceAxis.Vertical) is not { } target || shell is null ||
            !ShellSelection.CanStart(shell, ui.controller.Shells)) return Task.FromResult<Pane?>(null);
        return ui.PaneUi.SplitAsync(target, PaneStart.Shell(shell, target.Domain, ui.Programs.Shells), ui.PaneUi.Refuse, installed);
    }

    private Task CopyDevTextAsync(string text) => ui.Clipboard is { } clipboard
        ? clipboard.SetTextAsync(text) : throw new InvalidOperationException("Clipboard is unavailable.");

    private void OpenDevPalette(int count)
    {
        if (ui.palette.IsVisible) return;
        ui.search.Dismiss(false);
        if (ui.alcPanel.IsVisible) ui.alcPanel.Dismiss();
        ui.palette.OpenSearch(ui.CatalogUi.Commands().Concat(FakePaletteCommands.Create(count)), "fake command");
    }
    internal void ToolsToggleEffects() => Dev.Themes.ToggleEffects();

    internal Task<int> DevScreenshotThemesAsync(IReadOnlyList<TerminalTheme> themes, string folder,
        CancellationToken cancellation = default) => Dev.Themes.CaptureAsync(themes, folder, cancellation);

    private async Task SaveDevScreenshotAsync(string path, CancellationToken cancellation)
    {
        ui.UpdateLayout();
        await Dispatcher.UIThread.InvokeAsync(ui.UpdateLayout, DispatcherPriority.Render);
        cancellation.ThrowIfCancellationRequested();
        if (!ui.Context.Life.Ending) WindowPngCapture.Save(ui, path);
    }
}
