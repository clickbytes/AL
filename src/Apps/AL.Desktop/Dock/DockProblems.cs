using AL.Workspaces;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed class DockProblems(
    IPanes panes, IActivePane active, SessionController host, INavigator navigator, INotices notices,
    IWindowLife life, Func<bool> visible, Func<TerminalLocation, Task> open)
{
    private sealed record ProblemSource(Guid Screen, Guid Pane, TerminalView View, SessionController Owner, long Activation)
    {
        internal bool Available(IPanes panes, SessionController host) => Owner.Activation == Activation &&
            panes.Layouts.TryGetValue(Screen, out var layout) && layout.Panes.Any(p => p.PaneId == Pane) &&
            (panes.Views.GetValueOrDefault(Pane)?.Controller ?? host) == Owner;
    }

    private sealed record DockProblem(ProblemSource Source, OutputDiagnostic Diagnostic);
    private DockList<DockProblem> dockProblems = null!;
    private ProblemSource? pinnedProblems;
    private (ProblemSource Source, long Offset, int Scroll)? lastProblemScan;
    private bool scanningProblems;

    private ProblemSource? ActiveProblemSource() => panes.DisplayedScreen is Guid screen && panes.ActiveLayout is { } layout
        ? new(screen, layout.ActivePaneId, active.Terminal, active.Controller, active.Controller.Activation) : null;

    internal Control Build(FilesPalette colors)
    {
        var pin = WorkspaceButtonStyle.CreateOutline("Pin terminal", colors.Text, colors.Border, "DockProblemsPin");
        pin.Click += (_, _) =>
        {
            pinnedProblems = pinnedProblems is null ? ActiveProblemSource() : null;
            pin.Content = pinnedProblems is null ? "Pin terminal" : "Follow active pane";
            lastProblemScan = null;
            Refresh();
        };
        return dockProblems = new DockList<DockProblem>("DockProblemList", colors.Text, colors.Muted, pin, PreviewDockProblemAsync);
    }

    internal void Refresh()
    {
        var source = pinnedProblems ?? ActiveProblemSource();
        if (source is not null) panes.Views.GetValueOrDefault(source.Pane)?.Latest();
        if (source is null || !source.Available(panes, host) || source.View.SearchFrame is not { } frame)
        {
            lastProblemScan = null;
            dockProblems.Update(pinnedProblems is null ? "No terminal output." : "Pinned terminal unavailable.", []);
            return;
        }
        var scan = (source, frame.Offset, source.View.HistoryOffset);
        if (lastProblemScan?.Source != source)
        {
            lastProblemScan = null;
            dockProblems.Update("Reading terminal output…", []);
        }
        if (scanningProblems || lastProblemScan == scan) return;
        scanningProblems = true;
        _ = UiCommand.RunAsync(async () =>
        {
            try
            {
                var diagnostics = await source.View.ReadOutputDiagnosticsAsync();
                if (life.Ending || !visible() ||
                    (pinnedProblems ?? ActiveProblemSource()) != source || !source.Available(panes, host)) return;
                lastProblemScan = scan;
                var label = source.Owner.Current is { } live ? $"{WorkspaceStyle.ProfileLabel(live.Shell)} · PID {live.ProcessId}" : "Terminal";
                var count = diagnostics.Count switch { 0 => "No problems in recent output", 1 => "1 problem",
                    _ => $"{diagnostics.Count} problems" };
                var scope = pinnedProblems is null ? "Following" : "Pinned";
                dockProblems.Update($"{scope} · {label}\n{count}", diagnostics.Select(item =>
                    new DockRow<DockProblem>(item.Location.Display, item.Message, new(source, item))).ToArray());
            }
            finally
            {
                scanningProblems = false;
                if (!life.Ending && visible() &&
                    (pinnedProblems ?? ActiveProblemSource()) != source)
                    Refresh();
            }
        }, "Read dock problems");
    }

    private async Task PreviewDockProblemAsync(DockProblem target)
    {
        var source = target.Source;
        if (source != (pinnedProblems ?? ActiveProblemSource()) || !source.Available(panes, host))
        {
            notices.Refuse(CommandAvailability.Outdated);
            return;
        }
        if (source.Screen != panes.DisplayedScreen) await navigator.ShowScreenAsync(source.Screen);
        if (source.Available(panes, host) && source.Screen == panes.DisplayedScreen) navigator.FocusPane(source.Pane);
        if (source != ActiveProblemSource()) { notices.Refuse(CommandAvailability.Outdated); return; }
        await open(target.Diagnostic.Location);
    }
}
