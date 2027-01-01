using Avalonia;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed class DockWatch(
    IActivePane activePane, PortWatch ports, Func<Task> start, Func<DockWatch.Entry?> watchedNow,
    Action stop, Action hideNarrowDock)
{
    internal sealed record Entry(string Label, string Condition, Func<Task> Go);

    private TextBlock dockWatchText = null!;
    private Button dockPortStop = null!;
    private Button dockWatchStart = null!, dockWatchStop = null!, dockWatchGo = null!;

    internal Control Build(FilesPalette colors)
    {
        dockWatchText = WorkspaceStyle.Label("", colors.Text);
        dockWatchText.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        dockWatchText.Name = "DockWatchStatus";
        dockWatchStart = WorkspaceButtonStyle.CreateOutline("Watch this terminal…", colors.Text, colors.Border, "DockWatchStart");
        dockWatchStop = WorkspaceButtonStyle.CreateOutline("Stop watch", colors.Text, colors.Border, "DockWatchStop");
        dockWatchGo = WorkspaceButtonStyle.CreateOutline("Go to terminal", colors.Text, colors.Border, "DockWatchGo");
        dockPortStop = WorkspaceButtonStyle.CreateOutline("Stop port watch", colors.Text, colors.Border, "DockPortStop");
        dockPortStop.IsVisible = false;
        dockPortStop.Click += (_, _) => ports.Stop();
        dockWatchStart.Click += (_, _) => _ = UiCommand.RunAsync(async () =>
        {
            await start();
            Refresh();
        }, "Watch terminal");
        dockWatchGo.Click += (_, _) =>
        {
            if (watchedNow() is not { } target) return;
            hideNarrowDock();
            _ = UiCommand.RunAsync(target.Go, "Go to watched terminal");
        };
        dockWatchStop.Click += (_, _) => { stop(); Refresh(); };
        return new StackPanel
        {
            Margin = new Thickness(9, 10), Spacing = 8,
            Children = { dockWatchText, dockWatchGo, dockWatchStop, dockWatchStart, dockPortStop }
        };
    }

    internal void Refresh()
    {
        var watched = watchedNow();
        var port = ports.Port;
        dockPortStop.IsVisible = port is not null;
        if (port is not null) dockPortStop.Content = $"Stop watching TCP {port}";
        dockWatchText.Text = watched is { } watch ? $"Watching {watch.Label}\n{watch.Condition}" :
            port is not null ? $"Watching TCP {port} for changes." :
            "No active watch. Get a notification when a command finishes, output changes or an agent needs input.";
        dockWatchGo.IsVisible = dockWatchStop.IsVisible = watched is not null;
        dockWatchStart.Content = watched is null ? "Watch this terminal…" : "Change watch…";
        dockWatchStart.IsEnabled = activePane.Controller.Current is { Exited: false } && activePane.Controller.Frame is not null;
    }
}
