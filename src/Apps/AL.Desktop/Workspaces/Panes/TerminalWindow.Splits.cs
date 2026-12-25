using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private const string NoRoomToSplit = "Open a screen with room for another pane before splitting.";

    /// <summary>The pane to split and everything around it that must stay the same until the new pane is shown.</summary>
    private sealed record PaneSplitTarget(Guid Screen, WorkspaceLayout Layout, WorkspaceAxis Axis, Guid Generation,
        long Revision, string? Domain);

    // Null when no screen is shown or it has no room.
    private PaneSplitTarget? CaptureSplit(WorkspaceAxis axis) =>
        displayedTab is Guid screen && ActiveLayout is { Panes.Count: < WorkspaceLayout.MaximumPanes } layout
            ? new(screen, layout, axis, controller.Generation, navigation.Revision, preferredDomain) : null;

    private bool IsCurrent(PaneSplitTarget target) => !closing && controller.Connected &&
        controller.Generation == target.Generation && displayedTab == target.Screen &&
        navigation.Revision == target.Revision && ActiveLayout == target.Layout && preferredDomain == target.Domain;

    private async Task SplitWorkspaceAsync(WorkspaceAxis axis)
    {
        if (splitting || closing || importingScreen || restoringMainSnapshot || !controller.Connected ||
            displayedTab is null || ActiveLayout is null) return;
        var shell = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        if (CaptureSplit(axis) is not { } target || shell is null || !ShellSelection.CanStart(shell, controller.Shells))
        {
            Notify("Choose an available shell and leave room for a new pane.", NoticeSeverity.Warning);
            return;
        }
        await SplitAsync(target, PaneSplitStart.Shell(shell, target.Domain, Shells), Refuse);
    }

    /// <summary>Starts a terminal beside the captured pane and selects it. Null after the reason was said.</summary>
    /// <param name="installed">Runs before the new pane is drawn.</param>
    private async Task<WorkspacePaneView?> SplitAsync(PaneSplitTarget target, PaneSplitStart start, Action<string> say,
        Action<WorkspacePaneView>? installed = null)
    {
        void Report(string message) { if (!closing) say(message); }

        if (splitting || importingScreen || restoringMainSnapshot || !IsCurrent(target))
        {
            Report("The screen changed. Nothing was started.");
            return null;
        }
        splitting = true;
        try
        {
            await using var operation = new PaneSplitOperation(target.Layout, target.Axis, target.Generation, start);
            var next = await operation.PrepareAsync(() => IsCurrent(target),
                leaf => new WorkspacePaneView(leaf, ActivateWorkspacePane, committedTheme)
                {
                    ExpectedGeneration = target.Generation
                }, Report, ReportFromTerminal);
            if (next is null) return null;
            if (!IsCurrent(target) || operation.Install(paneState, next, ConfigurePaneMenu) is not { } pane)
            {
                Report(start.Unplaced);
                return null;
            }
            pane.Controller.Changed += RefreshActivePane;
            installed?.Invoke(pane);
            ShowPaneLayout(next);
            if (operation.Ended is { } ended)
            {
                ShowPaneEnd(target.Screen, pane.PaneId, ended.Session, target.Generation, ended.End, ended.End.Frame);
                return pane;
            }
            // Rebuilding the visual tree can restore focus to the old terminal,
            // activating its pane again through GotFocus. Select the split once.
            if (displayedTab != target.Screen || panes.GetValueOrDefault(pane.PaneId) != pane) return pane;
            ActivateWorkspacePane(pane.PaneId);
            await pane.Controller.ClaimIfFreeAsync();
            if (!closing) tools.ReturnToTerminal();
            if (!closing && displayedTab == target.Screen && ActivePane == pane) pane.FocusTerminal();
            return pane;
        }
        finally { splitting = false; }
    }

    private void Refuse(string message) => Notify(message, NoticeSeverity.Warning);

    // What a split button offers beside its own click: the default shell, then each account.
    private void FillSplitMenu(ItemCollection items, WorkspaceAxis axis, Func<bool> select)
    {
        if ((defaultShell ?? WorkspaceTabs.Preferred(controller.Shells)) is { } shell)
        {
            var item = new MenuItem { Header = $"{ShellChoiceName(shell)} · Default" };
            item.Click += async (_, _) => { if (select()) await SplitWorkspaceAsync(axis); };
            items.Add(item);
        }
        FillAgentSplits(items, axis, select);
    }

    private void FillAgentSplits(ItemCollection items, WorkspaceAxis? axis, Func<bool> select) =>
        AgentSplitMenu.Fill(items, AgentAccounts.Shared.CommandProfiles(), axis,
            async (account, direction) => { if (select()) await SplitWithAgentAsync(account, direction); },
            () => OpenSettingsTargetAsync(new SettingsTarget("agents")));
}
