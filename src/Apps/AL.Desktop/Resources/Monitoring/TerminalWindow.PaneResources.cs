using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private Flyout? paneResourcesPopup;
    private PaneResourcesFlyout? paneResourcesContent;
    private (Guid Pane, Guid Generation, Guid Session)? inspectedPane;
    private bool resourcePinned;

    private void ShowPaneResources(Guid pane, Control anchor)
    {
        if (ResolveResourceOwner(pane) is not { Current: { } session } owner) return;
        paneResourcesPopup?.Hide();
        resourcePinned = false;
        inspectedPane = (pane, owner.Generation, session.Id);
        var content = new PaneResourcesFlyout(Text, Muted, Accent, ThemeBorder,
            () => { paneResourcesPopup?.Hide(); _ = OpenBudgetsAsync(); },
            () => { resourcePinned = true; SetInspector(true); paneResourcesPopup?.Hide(); });
        content.ApplyLimit += ApplySessionLimit;
        var popup = new Flyout
        {
            Content = new Border { Background = Surface, Child = content },
            Placement = PlacementMode.BottomEdgeAlignedRight
        };
        popup.Closed += (_, _) =>
        {
            if (paneResourcesPopup != popup) return;
            paneResourcesPopup = null;
            paneResourcesContent = null;
            if (!resourcePinned) inspectedPane = null;
            SyncResourceTarget();
        };
        paneResourcesContent = content;
        paneResourcesPopup = popup;
        popup.ShowAt(anchor);
        ReloadResources();
    }

    private SessionController? ResolveResourceOwner(Guid pane) =>
        PrimaryViewId == pane ? controller : panes.TryGetValue(pane, out var view) ? view.Controller : null;

    private string? InspectedPaneContext(Guid? pane) =>
        displayedTab is Guid screen && pane is Guid id ?
            $"{ScreenTitle(screen, tabs.Views.ToList().FindIndex(s => s.ViewId == screen))} › {PalettePaneLabel(screen, id)}" : null;
}
