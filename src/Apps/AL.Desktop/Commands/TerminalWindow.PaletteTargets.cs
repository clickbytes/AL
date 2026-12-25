namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private string PaletteSessionLabel() => Workspace.DisplayName ?? "Session";

    private string PaletteScreenLabel(Guid id)
    {
        var index = tabs.Views.ToList().FindIndex(tab => tab.ViewId == id);
        return $"{PaletteSessionLabel()} / {ScreenTitle(id, index)}";
    }

    private string PalettePaneLabel(Guid screen, Guid pane)
    {
        if (paneNames.TryGetValue(pane, out var name)) return name;
        var index = layouts.GetValueOrDefault(screen)?.Panes.ToList().FindIndex(item => item.PaneId == pane) ?? -1;
        return index >= 0 ? $"Pane {index + 1}" : "Pane";
    }

    private IEnumerable<WorkspaceCommand> PaletteNavigationCommands()
    {
        yield return new("AL Home", "Ctrl+Shift+H", async () =>
        {
            await tools.OpenAsync(WorkspaceToolHost.HomePage);
        }, "dashboard overview", Id: "app.home");

        yield return new("Resume session…", "", OpenSessionCatalogAsync, "restore saved workspaces",
            PaletteCategory.Session, Id: "session.resume");

        yield return new("Agent history…", "", () => OpenAgentHistoryAsync(), "runs resume conversation",
            PaletteCategory.Session, Id: WorkspaceActionIds.AgentHistory);

        if (!isDiagnostic)
            yield return new("Close window", "", () =>
            {
                Close();
                return Task.CompletedTask;
            }, "exit", PaletteCategory.Window, PaletteSessionLabel(), Id: "window.close");

        var windows = OpenSessionWindows();
        foreach (var window in windows.DistinctBy(window => window.Workspace.Id))
        {
            var id = window.Workspace.Id;
            if (id == Workspace.Id || !windows.Any(w => w.Workspace.Id == id && w.tabs.Views.Count > 0)) continue;
            yield return new("Switch session", "", () =>
            {
                FocusOpenSession(id);
                return Task.CompletedTask;
            }, "workspace", PaletteCategory.Session, window.PaletteSessionLabel(), Id: "session.switch", TargetId: id);
        }

        var windowNumber = 0;
        foreach (var window in windows)
        {
            var label = $"Window {++windowNumber} · {window.PaletteSessionLabel()}";
            if (window != this)
                yield return new("Switch window", "", () =>
                {
                    if (OpenSessionWindows().Contains(window)) window.FocusWorkspace(history: false);
                    return Task.CompletedTask;
                }, Category: PaletteCategory.Window, Target: label, Id: "window.switch", TargetId: window.snapshotMap.WindowId);
            if (window.Workspace.Id != Workspace.Id) continue;

            var seen = new HashSet<Guid>();
            foreach (var tab in window.tabs.Views)
            {
                var screen = tab.ViewId;
                if (!seen.Add(screen) || window == this && screen == displayedTab) continue;
                yield return new("Switch screen", "", async () =>
                {
                    if (!OpenSessionWindows().Contains(window) || window.tabs.FindView(screen) is null) return;
                    window.FocusWorkspace(history: false);
                    await window.SelectViewAsync(screen);
                }, "select tab", PaletteCategory.Screen, window.PaletteScreenLabel(screen), Id: "screen.switch",
                    TargetId: screen, Variant: window.snapshotMap.WindowId.ToString("N"));
            }
        }

        if (displayedTab is not Guid activeScreen || ActiveLayout is not { } layout || tools.IsVisible) yield break;
        foreach (var leaf in layout.Panes)
        {
            var pane = leaf.PaneId;
            if (pane == layout.ActivePaneId) continue;
            yield return new("Focus pane", "", () =>
            {
                if (!tools.IsVisible && displayedTab == activeScreen &&
                    ActiveLayout?.Panes.Any(item => item.PaneId == pane) == true)
                    FocusPane(pane);
                return Task.CompletedTask;
            }, "select terminal panel", PaletteCategory.Pane, $"{PaletteScreenLabel(activeScreen)} / {PalettePaneLabel(activeScreen, pane)}",
                Id: "pane.focus", TargetId: pane);
        }
    }

    private async Task PreviewPaletteTerminalAsync(OverviewTarget target, Func<bool> current)
    {
        bool StillSelected() => current() && target.Matches(ActiveController.Generation, ActiveController.Current);
        if (!StillSelected()) return;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            var frame = await target.SnapshotAsync(timeout.Token);
            if (!StillSelected()) return;
            var row = new SessionOverviewRow(target, "Read-only", true, "Preview", false);
            if (await ShowTerminalPreviewAsync(row, frame) && StillSelected())
                RestoreWorkspaceFocus();
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or
            OperationCanceledException or TimeoutException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or InvalidDataException)
        {
            if (!closing) Notify("Terminal preview unavailable.", NoticeSeverity.Warning);
        }
    }
}
