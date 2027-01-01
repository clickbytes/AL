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
        var layout = layouts.GetValueOrDefault(screen);
        // The name of the pane's header; a pane without a terminal is named by what it last showed.
        if (layout is not null && DisplayedPaneNames(layout).TryGetValue(pane, out var shown)) return shown;
        if (restoredPaneBindings.GetValueOrDefault(pane) is { } saved) return Services.Titles.Saved([saved])[saved.Id];
        if (paneNames.TryGetValue(pane, out var name)) return name;
        var index = layout?.Panes.ToList().FindIndex(item => item.PaneId == pane) ?? -1;
        return index >= 0 ? $"Pane {index + 1}" : "Pane";
    }

    private IEnumerable<WorkspaceCommand> PaletteNavigationCommands(CommandAvailability state)
    {
        yield return new("Home", "", async () =>
        {
            await tools.OpenAsync(WorkspaceToolHost.HomePage);
        }, "dashboard overview", Id: WorkspaceActionIds.Home);

        yield return new("Agent history", "", () => OpenAgentHistoryAsync(), "runs resume conversation",
            PaletteCategory.Session, Id: WorkspaceActionIds.AgentHistory);
        yield return new("Open Files", "", () => OpenWorkspaceToolAsync(FilesPage), "file manager folders copy move commander",
            PaletteCategory.App, Id: WorkspaceActionIds.Files);

        yield return new("Close window", "", () =>
        {
            RequestClose();
            return Task.CompletedTask;
        }, "exit", PaletteCategory.Window, PaletteSessionLabel(), Id: "window.close");

        var windows = OpenSessionWindows();
        foreach (var window in windows.DistinctBy(window => window.Workspace.Id))
        {
            var id = window.Workspace.Id;
            if (id == Workspace.Id || !windows.Any(w => w.Workspace.Id == id && w.tabs.Views.Count > 0)) continue;
            yield return new("Go to session", "", () =>
            {
                FocusOpenSession(id);
                return Task.CompletedTask;
            }, "switch workspace", PaletteCategory.Session, window.PaletteSessionLabel(), Id: "session.switch",
                TargetId: id, PerObject: true);
        }

        var windowNumber = 0;
        foreach (var window in windows)
        {
            if (window.IsShownInFrame) windowNumber++;
            var label = $"Window {windowNumber} · {window.PaletteSessionLabel()}";
            if (window != this && window.IsShownInFrame)
                yield return new("Go to window", "", () =>
                {
                    if (OpenSessionWindows().Contains(window)) window.FocusWorkspace();
                    return Task.CompletedTask;
                }, "switch", PaletteCategory.Window, label, Id: "window.switch", TargetId: window.snapshotMap.WindowId,
                    PerObject: true);
            if (window.Workspace.Id != Workspace.Id) continue;

            var seen = new HashSet<Guid>();
            var number = 0;
            foreach (var tab in window.tabs.Views)
            {
                var screen = tab.ViewId;
                if (!seen.Add(screen)) continue;
                number++;
                // The first nine screens of this window are the targets of the screen shortcuts.
                var own = window == this && number <= 9;
                yield return new("Go to screen", "", async () =>
                {
                    if (!OpenSessionWindows().Contains(window) || window.tabs.FindView(screen) is null) return;
                    window.FocusWorkspace();
                    await window.SelectViewAsync(screen);
                }, $"switch select tab screen {number}", PaletteCategory.Screen, window.PaletteScreenLabel(screen),
                    Id: own ? WorkspaceActionIds.ScreenSelect : "screen.switch", TargetId: screen,
                    Variant: own ? $"{number}" : window.snapshotMap.WindowId.ToString("N"), PerObject: true);
            }
        }

        if (displayedTab is not Guid activeScreen || ActiveLayout is not { } layout) yield break;
        foreach (var leaf in layout.Panes)
        {
            var pane = leaf.PaneId;
            if (pane == layout.ActivePaneId) continue;
            yield return new("Go to pane", "", () =>
            {
                if (!tools.IsVisible && displayedTab == activeScreen &&
                    ActiveLayout?.Panes.Any(item => item.PaneId == pane) == true)
                    FocusPane(pane);
                return Task.CompletedTask;
            }, "focus select terminal panel", PaletteCategory.Pane,
                $"{PaletteScreenLabel(activeScreen)} / {PalettePaneLabel(activeScreen, pane)}",
                state.Screen, "pane.focus", TargetId: pane, PerObject: true);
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
            var title = Services.Titles.For(target.Session.Id, target.Session.Shell);
            var row = new SessionOverviewRow(target, new(title, null, null, null, "Read-only"), true, false);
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
