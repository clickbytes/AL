using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace AL.Desktop;

// Dev commands for diagnostics, snapshots and visual checks. Logic lives in Dev/Tools; this partial only wires the window.
internal sealed partial class TerminalWindow
{
    private const int ToolsFakeCommandCount = 500;
    private static readonly TimeSpan ToolsCycleDelay = TimeSpan.FromMilliseconds(1200);
    private readonly SelfUsageTracker toolsSelfUsage = new();
    private readonly EffectsOverride toolsEffects = new();
    private CancellationTokenSource? toolsTour;
    private string? toolsBaseTitle;
    private bool toolsAttached;

    private IEnumerable<WorkspaceCommand> DevToolCommands()
    {
        var focused = DevFocusedTerminal();
        var noTerminal = focused.Session is null ? "No terminal is attached." : null;
        var noTheme = HasThemeCapability ? null : "Theme changes are unavailable.";
        yield return new("Dev · Copy resource snapshot", "", ToolsCopySnapshotAsync, "json cpu memory history clipboard",
            PaletteCategory.Dev, Id: "dev.tools.snapshot", UnavailableReason: noTerminal);
        yield return new("Dev · Copy diagnostics", "", ToolsCopyDiagnosticsAsync, "version system dpi report clipboard",
            PaletteCategory.Dev, Id: "dev.tools.diagnostics");
        yield return new("Dev · AL self-usage", "", ToolsSelfUsageAsync, "memory handles threads working set",
            PaletteCategory.Dev, Id: "dev.tools.selfusage");
        yield return new("Dev · AL self-usage · Reset baseline", "", () =>
        {
            toolsSelfUsage.Reset();
            DevFocusedTerminal().Notify("Self-usage baseline reset");
            return Task.CompletedTask;
        }, "memory handles threads", PaletteCategory.Dev, Id: "dev.tools.selfusage.reset");
        yield return new($"Dev · Palette with {ToolsFakeCommandCount} commands", "", () =>
        {
            ToolsOpenFakePalette();
            return Task.CompletedTask;
        }, "filter scroll shadow stress", PaletteCategory.Dev, Id: "dev.tools.palette");
        yield return new("Dev · Screenshot all themes", "", ToolsScreenshotThemesAsync, "png render capture",
            PaletteCategory.Dev, Id: "dev.tools.screenshots", UnavailableReason: noTheme);
        yield return new("Dev · Cycle themes", "", ToolsCycleThemesAsync, "preview escape",
            PaletteCategory.Dev, Id: "dev.tools.cycle", UnavailableReason: noTheme);
        yield return new("Dev · Toggle shadows and fades", "", () =>
        {
            ToolsToggleEffects();
            return Task.CompletedTask;
        }, "shadow gradient appearance", PaletteCategory.Dev, Id: "dev.tools.effects");
        yield return new("Dev · Open dev folder", "", () =>
        {
            ToolsOpenFolder();
            return Task.CompletedTask;
        }, "explorer files", PaletteCategory.Dev, Id: "dev.tools.folder");
    }

    // The dev marker, Escape handling and cleanup on disable need window events; attach them once the window is open.
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ToolsAttach();
    }

    private void ToolsAttach()
    {
        if (toolsAttached) return;
        toolsAttached = true;
        toolsBaseTitle = Title;
        dev.Changed += ToolsSyncDevMode;
        AddHandler(KeyDownEvent, ToolsOnKeyDown, RoutingStrategies.Tunnel);
        ToolsSyncDevMode();
    }

    private void ToolsSyncDevMode()
    {
        Title = DevTitle.Compose(toolsBaseTitle, dev.Enabled);
        if (dev.Enabled) return;
        ToolsStopTour();
        ToolsRestoreEffects();
    }

    private void ToolsOnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || toolsTour is null) return;
        ToolsStopTour();
        e.Handled = true;
    }

    private void ToolsStopTour() => toolsTour?.Cancel();

    private async Task ToolsCopySnapshotAsync()
    {
        var target = DevFocusedTerminal();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var snapshot = await target.ReadSnapshotAsync(timeout.Token);
            await ToolsCopyAsync(ResourceSnapshotJson.Write(snapshot, target.History));
            target.Notify("Resource snapshot copied");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            target.Notify("Resource snapshot failed: " + error.Message, failed: true);
        }
    }

    private async Task ToolsCopyDiagnosticsAsync()
    {
        var target = DevFocusedTerminal();
        try
        {
            await ToolsCopyAsync(DiagnosticsReport.Format(ToolsDiagnostics(target)));
            target.Notify("Diagnostics copied");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            target.Notify("Diagnostics failed: " + error.Message, failed: true);
        }
    }

    private DiagnosticsInfo ToolsDiagnostics(DevTerminal target)
    {
        var assembly = typeof(TerminalWindow).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString() ?? "unknown";
        var appearance = currentAppearance;
        return new(version, RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
            RuntimeInformation.OSArchitecture.ToString(), Environment.ProcessorCount, RenderScaling,
            (int)Bounds.Width, (int)Bounds.Height, terminal.ColorTheme.Name,
            appearance?.UiFamily ?? "?", appearance?.TerminalFamily ?? "?", appearance?.ReducedEffects ?? false,
            toolsEffects.Active, dev.Enabled, tabs.Views.Count, DevScreenTerminals().Count, DevMode.Directory, target.Label);
    }

    private async Task ToolsSelfUsageAsync()
    {
        var target = DevFocusedTerminal();
        var text = toolsSelfUsage.Describe(SelfUsageProbe.Read());
        try
        {
            await ToolsCopyAsync(text);
            target.Notify(text + " · copied");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            target.Notify(text);
        }
    }

    private Task ToolsCopyAsync(string text) =>
        Clipboard is { } clipboard ? clipboard.SetTextAsync(text) : throw new InvalidOperationException("Clipboard is unavailable.");

    // The palette ignores Open while a command runs, so open it once the command has returned.
    private void ToolsOpenFakePalette() => Dispatcher.UIThread.Post(() =>
    {
        if (closing || palette.IsVisible) return;
        search.Dismiss(false);
        if (alcPanel.IsVisible) alcPanel.Dismiss();
        palette.Open(Commands().Concat(FakePaletteCommands.Create(ToolsFakeCommandCount)));
    }, DispatcherPriority.Background);

    private async Task ToolsScreenshotThemesAsync()
    {
        var target = DevFocusedTerminal();
        var folder = Path.Combine(DevMode.Directory, "screens", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        try
        {
            var saved = await DevScreenshotThemesAsync(TerminalTheme.All, folder);
            target.Notify($"{saved} screenshots saved");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            target.Notify("Screenshots failed: " + error.Message, failed: true);
        }
    }

    // Applies each theme without committing it, saves the window as <theme>.png and restores the committed theme.
    internal async Task<int> DevScreenshotThemesAsync(IReadOnlyList<TerminalTheme> themes, string folder,
        CancellationToken cancellation = default)
    {
        var cancel = ToolsBeginTour(cancellation, out var tour, themes);
        try
        {
            return await ThemeTourRunner.RunAsync(tour, async theme =>
            {
                await ToolsSettleAsync();
                WindowPngCapture.Save(this, Path.Combine(folder, WindowPngCapture.FileName(theme.Name)));
            }, cancel.Token);
        }
        finally { ToolsEndTour(cancel); }
    }

    private async Task ToolsCycleThemesAsync()
    {
        if (toolsTour is not null)
        {
            ToolsStopTour();
            return;
        }
        var target = DevFocusedTerminal();
        var cancel = ToolsBeginTour(default, out var tour, TerminalTheme.All);
        try
        {
            target.Notify("Cycling themes · Esc stops");
            var shown = await ThemeTourRunner.RunAsync(tour, theme => Task.Delay(ToolsCycleDelay, cancel.Token), cancel.Token);
            target.Notify($"{shown} themes shown");
        }
        finally { ToolsEndTour(cancel); }
    }

    private CancellationTokenSource ToolsBeginTour(CancellationToken outer, out ThemeTour tour, IReadOnlyList<TerminalTheme> themes)
    {
        if (toolsTour is not null) throw new InvalidOperationException("A theme tour is already running.");
        var cancel = CancellationTokenSource.CreateLinkedTokenSource(outer);
        toolsTour = cancel;
        tour = new ThemeTour(themes, committedTheme, ApplyTheme);
        return cancel;
    }

    private void ToolsEndTour(CancellationTokenSource cancel)
    {
        if (ReferenceEquals(toolsTour, cancel)) toolsTour = null;
        cancel.Dispose();
    }

    // Lets layout and pending UI work finish so the render shows the new theme.
    private async Task ToolsSettleAsync()
    {
        UpdateLayout();
        await Dispatcher.UIThread.InvokeAsync(UpdateLayout, DispatcherPriority.Render);
    }

    private void ToolsToggleEffects()
    {
        var target = DevFocusedTerminal();
        var next = toolsEffects.Toggle(appearancePreferences, currentAppearance?.ReducedEffects ?? false);
        appearancePreferences = next;
        ApplyTheme(committedTheme);
        target.Notify(toolsEffects.Active
            ? $"Shadows and fades {(next.ReducedEffects == true ? "off" : "on")} (temporary)" : "Shadows and fades restored");
    }

    private void ToolsRestoreEffects()
    {
        if (toolsEffects.Restore(appearancePreferences) is not { } restored) return;
        appearancePreferences = restored;
        ApplyTheme(committedTheme);
    }

    private void ToolsOpenFolder()
    {
        var target = DevFocusedTerminal();
        try { target.Notify("Opened " + DevFolderLauncher.Open()); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            target.Notify("Open dev folder failed: " + error.Message, failed: true);
        }
    }
}
