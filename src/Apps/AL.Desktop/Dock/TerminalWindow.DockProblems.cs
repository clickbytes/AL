using AL.Workspaces;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private sealed record ProblemSource(Guid Screen, Guid Pane, TerminalView View, SessionController Owner, long Activation)
    {
        internal bool Available(TerminalWindow window) => Owner.Activation == Activation &&
            window.layouts.TryGetValue(Screen, out var layout) && layout.Panes.Any(p => p.PaneId == Pane) &&
            (window.panes.GetValueOrDefault(Pane)?.Controller ?? window.controller) == Owner;
    }

    private sealed record DockProblem(ProblemSource Source, OutputDiagnostic Diagnostic);
    private DockList<DockProblem> dockProblems = null!;
    private ProblemSource? pinnedProblems;
    private (ProblemSource Source, long Offset, int Scroll)? lastProblemScan;
    private bool scanningProblems;

    private ProblemSource? ActiveProblemSource() => displayedTab is Guid screen && ActiveLayout is { } layout
        ? new(screen, layout.ActivePaneId, ActiveTerminal, ActiveController, ActiveController.Activation) : null;

    private Control BuildDockProblems()
    {
        var pin = WorkspaceButtonStyle.CreateOutline("Pin terminal", Text, ThemeBorder, "DockProblemsPin");
        pin.Click += (_, _) =>
        {
            pinnedProblems = pinnedProblems is null ? ActiveProblemSource() : null;
            pin.Content = pinnedProblems is null ? "Pin terminal" : "Follow active pane";
            lastProblemScan = null;
            RefreshDockProblems();
        };
        return dockProblems = new DockList<DockProblem>("DockProblemList", Text, Muted, pin, PreviewDockProblemAsync);
    }

    private void RefreshDockProblems()
    {
        var source = pinnedProblems ?? ActiveProblemSource();
        if (source is not null) panes.GetValueOrDefault(source.Pane)?.Latest();
        if (source is null || !source.Available(this) || source.View.SearchFrame is not { } frame)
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
                if (closing || !inspectorDock.IsVisible || !rightDock.Shows(DockToolIds.Problems) ||
                    (pinnedProblems ?? ActiveProblemSource()) != source || !source.Available(this)) return;
                lastProblemScan = scan;
                var label = source.Owner.Current is { } live ? $"{ShellName(live.Shell)} · PID {live.ProcessId}" : "Terminal";
                var count = diagnostics.Count switch { 0 => "No problems in recent output", 1 => "1 problem",
                    _ => $"{diagnostics.Count} problems" };
                var scope = pinnedProblems is null ? "Following" : "Pinned";
                dockProblems.Update($"{scope} · {label}\n{count}", diagnostics.Select(item =>
                    new DockRow<DockProblem>(item.Location.Display, item.Message, new(source, item))).ToArray());
            }
            finally
            {
                scanningProblems = false;
                if (!closing && inspectorDock.IsVisible && rightDock.Shows(DockToolIds.Problems) &&
                    (pinnedProblems ?? ActiveProblemSource()) != source)
                    RefreshDockProblems();
            }
        }, "Read dock problems");
    }

    private async Task PreviewDockProblemAsync(DockProblem target)
    {
        var source = target.Source;
        if (source != (pinnedProblems ?? ActiveProblemSource()) || !source.Available(this))
        {
            Refuse(CommandAvailability.Outdated);
            return;
        }
        if (source.Screen != displayedTab) await SelectViewAsync(source.Screen);
        if (source.Available(this) && source.Screen == displayedTab) FocusPane(source.Pane);
        if (source != ActiveProblemSource()) { Refuse(CommandAvailability.Outdated); return; }
        await UsePathAsync(target.Diagnostic.Location, OpenLocationAsync);
    }
}
