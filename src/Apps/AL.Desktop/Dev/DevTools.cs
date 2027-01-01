using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed record DevToolActions(Func<(double Scale, int Width, int Height)> Bounds,
    Func<string, Task> Copy, Action<int> OpenPalette);

internal sealed class DevTools(DevTerminals terminals, DevLifetime life, DevMode mode, DevThemes themes, WindowTheme look,
    WorkspaceTabs tabs, DevToolActions actions)
{
    private const int ToolsFakeCommandCount = 500;
    private readonly SelfUsageTracker toolsSelfUsage = new();

    internal IEnumerable<WorkspaceCommand> Commands()
    {
        var focused = terminals.Focused();
        var noTerminal = focused.Session is null ? "No terminal is attached." : null;
        yield return new("Dev · Copy resource snapshot", "", ToolsCopySnapshotAsync, "json cpu memory history clipboard",
            PaletteCategory.Dev, Id: "dev.tools.snapshot", UnavailableReason: noTerminal);
        yield return new("Dev · Copy diagnostics", "", ToolsCopyDiagnosticsAsync, "version system dpi report clipboard",
            PaletteCategory.Dev, Id: "dev.tools.diagnostics");
        yield return new("Dev · AL self-usage", "", ToolsSelfUsageAsync, "memory handles threads working set",
            PaletteCategory.Dev, Id: "dev.tools.selfusage");
        yield return new("Dev · AL self-usage · Reset baseline", "", () =>
        {
            toolsSelfUsage.Reset();
            terminals.Focused().Notify("Self-usage baseline reset");
            return Task.CompletedTask;
        }, "memory handles threads", PaletteCategory.Dev, Id: "dev.tools.selfusage.reset");
        yield return new($"Dev · Palette with {ToolsFakeCommandCount} commands", "", () =>
        {
            // The palette can open again after this command returns.
            Dispatcher.UIThread.Post(() =>
            {
                if (!life.Ending && mode.Enabled) actions.OpenPalette(ToolsFakeCommandCount);
            }, DispatcherPriority.Background);
            return Task.CompletedTask;
        }, "filter scroll shadow stress", PaletteCategory.Dev, Id: "dev.tools.palette");
        yield return new("Dev · Screenshot all themes", "", themes.ScreenshotAsync, "png render capture",
            PaletteCategory.Dev, Id: "dev.tools.screenshots");
        yield return new("Dev · Cycle themes", "", themes.CycleAsync, "preview escape",
            PaletteCategory.Dev, Id: "dev.tools.cycle");
        yield return new("Dev · Toggle shadows and fades", "", () =>
        {
            themes.ToggleEffects();
            return Task.CompletedTask;
        }, "shadow gradient appearance", PaletteCategory.Dev, Id: "dev.tools.effects");
        yield return new("Dev · Open dev folder", "", () =>
        {
            ToolsOpenFolder();
            return Task.CompletedTask;
        }, "explorer files", PaletteCategory.Dev, Id: "dev.tools.folder");
    }

    private async Task ToolsCopySnapshotAsync()
    {
        var target = terminals.Focused();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(life.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            var snapshot = await target.ReadSnapshotAsync(timeout.Token);
            if (life.Ending || !target.Current) return;
            await actions.Copy(ResourceSnapshotJson.Write(snapshot, target.History));
            target.Notify("Resource snapshot copied");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            target.Notify("Resource snapshot failed: " + error.Message, failed: true);
        }
    }

    private async Task ToolsCopyDiagnosticsAsync()
    {
        var target = terminals.Focused();
        try
        {
            await actions.Copy(DiagnosticsReport.Format(ToolsDiagnostics(target)));
            target.Notify("Diagnostics copied");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            target.Notify("Diagnostics failed: " + error.Message, failed: true);
        }
    }

    private DiagnosticsInfo ToolsDiagnostics(DevTerminal target)
    {
        var assembly = typeof(DevTools).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString() ?? "unknown";
        var appearance = look.Appearance;
        var size = actions.Bounds();
        return new(version, RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
            RuntimeInformation.OSArchitecture.ToString(), Environment.ProcessorCount, size.Scale,
            size.Width, size.Height, look.Shown.Name,
            appearance?.UiFamily ?? "?", appearance?.TerminalFamily ?? "?", appearance?.ReducedEffects ?? false,
            themes.EffectsActive, mode.Enabled, tabs.Views.Count, terminals.Screen().Count, DevMode.Directory, target.Label);
    }

    private async Task ToolsSelfUsageAsync()
    {
        var target = terminals.Focused();
        var text = toolsSelfUsage.Describe(SelfUsageProbe.Read());
        try
        {
            await actions.Copy(text);
            target.Notify(text + " · copied");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            target.Notify(text);
        }
    }

    private void ToolsOpenFolder()
    {
        var target = terminals.Focused();
        try { target.Notify("Opened " + DevFolderLauncher.Open()); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            target.Notify("Open dev folder failed: " + error.Message, failed: true);
        }
    }
}
