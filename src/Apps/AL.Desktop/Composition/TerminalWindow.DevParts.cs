using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly DevMode dev = DevMode.FromEnvironment();
    private bool devAttached;
    private DevParts? devParts;
    private DevParts Dev => devParts ??= new(Context, dev, noTerminal, parts.Terminals.Cpu.Samples,
        message => statusBar.Activity.Begin(message, animate: false), new(this),
        new(DevSplitAsync, (pane, screen) => RemovePaneAsync(pane, screen)),
        new(() => appearancePreferences, value => appearancePreferences = value, ApplyTheme, SaveDevScreenshotAsync),
        new(() => (RenderScaling, (int)Bounds.Width, (int)Bounds.Height), CopyDevTextAsync, OpenDevPalette));

    private IEnumerable<WorkspaceCommand> DevCommands() => Dev.Palette.Commands();
    internal IReadOnlyList<DevTerminal> DevScreenTerminals() => Dev.Terminals.Screen();
    internal DevTerminal DevFocusedTerminal() => Dev.Terminals.Focused();

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (devAttached) return;
        devAttached = true;
        var plainTitle = Title;
        dev.Changed += Sync;
        AddHandler(KeyDownEvent, DevKeyDown, RoutingStrategies.Tunnel);
        Closed += (_, _) =>
        {
            dev.Changed -= Sync;
            RemoveHandler(KeyDownEvent, DevKeyDown);
            devParts?.Dispose();
        };
        Sync();

        void Sync()
        {
            Title = DevTitle.Compose(plainTitle, dev.Enabled);
            if (!dev.Enabled) devParts?.Themes.Reset();
        }
    }

    private void DevKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || devParts?.Themes.Running != true) return;
        devParts.Themes.Stop();
        e.Handled = true;
    }

    private Task<Pane?> DevSplitAsync(Action<Pane> installed)
    {
        var shell = Context.Defaults.ShellFrom(controller.Shells);
        if (CaptureSplit(WorkspaceAxis.Vertical) is not { } target || shell is null ||
            !ShellSelection.CanStart(shell, controller.Shells)) return Task.FromResult<Pane?>(null);
        return SplitAsync(target, PaneStart.Shell(shell, target.Domain, Shells), Refuse, installed);
    }

    private Task CopyDevTextAsync(string text) => Clipboard is { } clipboard
        ? clipboard.SetTextAsync(text) : throw new InvalidOperationException("Clipboard is unavailable.");

    private void OpenDevPalette(int count)
    {
        if (palette.IsVisible) return;
        search.Dismiss(false);
        if (alcPanel.IsVisible) alcPanel.Dismiss();
        palette.Open(Commands().Concat(FakePaletteCommands.Create(count)));
    }

    private void ToolsToggleEffects() => Dev.Themes.ToggleEffects();

    internal Task<int> DevScreenshotThemesAsync(IReadOnlyList<TerminalTheme> themes, string folder,
        CancellationToken cancellation = default) => Dev.Themes.CaptureAsync(themes, folder, cancellation);

    private async Task SaveDevScreenshotAsync(string path, CancellationToken cancellation)
    {
        UpdateLayout();
        await Dispatcher.UIThread.InvokeAsync(UpdateLayout, DispatcherPriority.Render);
        cancellation.ThrowIfCancellationRequested();
        if (!Context.Life.Ending) WindowPngCapture.Save(this, path);
    }
}
