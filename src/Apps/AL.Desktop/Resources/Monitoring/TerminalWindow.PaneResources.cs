using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private Flyout? paneResourcesPopup;
    private PaneResourcesFlyout? paneResourcesContent;
    private (Guid Pane, Guid Generation, Guid Session, long Started, string? Context)? inspectedPane;
    private bool resourcePinned;
    private ResourceHistoryView? primaryPinnedResourceHistory;
    private Guid? primaryPinnedResourcePane;

    private void ShowPaneResources(Guid pane, Control anchor, ResourceHistoryMetric metric = ResourceHistoryMetric.Cpu,
        bool openAbove = false)
    {
        if (ResolveResourceOwner(pane) is not { Current: { } session } owner) return;
        paneResourcesPopup?.Hide();
        resourcePinned = false;
        inspectedPane = (pane, owner.Generation, session.Id, session.StartedUtcTicks, InspectedPaneContext(pane));
        var terminalPinEnabled = settings.Current.ResourceHeader == ResourceHeaderMode.Off;
        ResourceHistoryView? existingPin = null;
        if (terminalPinEnabled)
        {
            existingPin = pane == PrimaryViewId && primaryPinnedResourcePane == pane ? primaryPinnedResourceHistory
                : panes.TryGetValue(pane, out var view) ? view.PinnedResourceHistory : null;
        }
        var content = new PaneResourcesFlyout(Text, Muted, Accent, ThemeBorder,
            () => { paneResourcesPopup?.Hide(); _ = UiCommand.RunAsync(() => OpenResourcesAtAsync(session.Id), "Open Resources"); },
            PinResourceHistory, terminalPinEnabled ? () => ToggleTerminalResourceHistory(pane) : null,
            existingPin is not null);
        content.History.Metric = existingPin?.Metric ?? metric;
        content.History.RangeIndex = existingPin?.RangeIndex ?? 0;
        content.ApplyLimit += ApplySessionLimit;
        var popup = new PaneResourcesPopup
        {
            Content = CreateResourcesSurface(content, openAbove),
            Placement = openAbove ? PlacementMode.TopEdgeAlignedRight : PlacementMode.BottomEdgeAlignedRight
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

    private void PinResourceHistory()
    {
        if (paneResourcesContent is not { } content) return;
        resourcePinned = true;
        inspectorView.History.Metric = content.History.Metric;
        inspectorView.History.RangeIndex = content.History.RangeIndex;
        ShowDock(AL.Workspaces.WorkspaceDockView.Details);
        paneResourcesPopup?.Hide();
    }

    private void ToggleTerminalResourceHistory(Guid pane)
    {
        if (settings.Current.ResourceHeader != ResourceHeaderMode.Off ||
            paneResourcesContent is not { History: var history }) return;
        if (pane == PrimaryViewId)
        {
            primaryPinnedResourceHistory = PinnedResourceHistory.Toggle(terminalArea, primaryPinnedResourceHistory,
                history.Metric, history.RangeIndex, Text, Muted, Accent);
            primaryPinnedResourcePane = primaryPinnedResourceHistory is null ? null : pane;
        }
        else if (panes.TryGetValue(pane, out var view))
        {
            view.ToggleResourceHistoryPin(history.Metric, history.RangeIndex);
        }
        else return;
        RefreshFooterMetrics();
        paneResourcesPopup?.Hide();
    }

    // Frames the resources content with the shared overlay surface, so its border and shadow match the other overlays.
    // The margin leaves room for the shadow inside the popup window.
    private OverlaySurface CreateResourcesSurface(Control content, bool openAbove)
    {
        var surface = new OverlaySurface
        {
            Margin = new Thickness(16, openAbove ? 20 : 12, 16, openAbove ? 12 : 20), Padding = new Thickness(10), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(0), Background = Surface, BorderBrush = ThemeBorder, Child = content
        };
        if (currentAppearance is { } appearance)
        {
            surface.Background = Brush.Parse(appearance.Roles.OverlayBackground);
            surface.BorderBrush = Brush.Parse(appearance.Roles.OverlayBorder);
            surface.SetElevation(appearance, upward: openAbove);
        }
        return surface;
    }

    private SessionController? ResolveResourceOwner(Guid pane) =>
        PrimaryViewId == pane ? controller : panes.TryGetValue(pane, out var view) ? view.Controller : null;

    private string? InspectedPaneContext(Guid? pane) =>
        displayedTab is Guid screen && pane is Guid id ?
            $"{ScreenTitle(screen, tabs.Views.ToList().FindIndex(s => s.ViewId == screen))} › {PalettePaneLabel(screen, id)}" : null;

    // The popup presenter paints nothing itself, so only the overlay surface draws the frame and the shadow.
    private sealed class PaneResourcesPopup : Flyout
    {
        protected override Control CreatePresenter()
        {
            var presenter = base.CreatePresenter();
            presenter.ClipToBounds = false;
            if (presenter is TemplatedControl chrome)
            {
                chrome.Background = Brushes.Transparent;
                chrome.BorderBrush = Brushes.Transparent;
                chrome.BorderThickness = new Thickness(0);
                chrome.Padding = new Thickness(0);
                chrome.CornerRadius = new CornerRadius(0);
            }
            return presenter;
        }
    }
}
