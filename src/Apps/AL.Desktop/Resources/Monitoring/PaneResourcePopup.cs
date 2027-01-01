using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>One transient resource flyout and the terminal it can pin to the details dock.</summary>
internal sealed class PaneResourcePopup(IPanes panes, SettingsPresenter settings, ThemeBrushes brushes, WindowTheme theme,
    ResourceFocus focus, SessionInspectorView inspectorView, ResourcePage page, Action showDetails, Action refreshFooter,
    Func<Guid, string?> context, Action sync, Action reload,
    Action<ResourceTarget, AL.Session.Contracts.TerminalJobLimits> apply)
{
    private Flyout? popup;
    internal PaneResourcesFlyout? Content { get; private set; }

    internal void Hide() => popup?.Hide();

    internal void Show(Guid pane, Control anchor, ResourceHistoryMetric metric = ResourceHistoryMetric.Cpu,
        bool openAbove = false)
    {
        if (panes.Views.GetValueOrDefault(pane)?.Controller is not { Current: { } session } owner) return;
        this.popup?.Hide();
        focus.Inspect(new(pane, owner.Generation, session.Id, session.StartedUtcTicks, context(pane)));
        var terminalPinEnabled = settings.Current.ResourceHeader == ResourceHeaderMode.Off;
        var existingPin = terminalPinEnabled ? panes.Views.GetValueOrDefault(pane)?.PinnedResourceHistory : null;
        var content = new PaneResourcesFlyout(brushes.Text, brushes.Muted, brushes.Accent, brushes.Border,
            () => { this.popup?.Hide(); _ = UiCommand.RunAsync(() => page.OpenAsync(session.Id), "Open Resources"); },
            PinResourceHistory, terminalPinEnabled ? () => ToggleTerminalResourceHistory(pane) : null,
            existingPin is not null);
        content.History.Metric = existingPin?.Metric ?? metric;
        content.History.RangeIndex = existingPin?.RangeIndex ?? 0;
        content.ApplyLimit += apply;
        var popup = new PaneResourcesPopup
        {
            Content = CreateResourcesSurface(content, openAbove),
            Placement = openAbove ? PlacementMode.TopEdgeAlignedRight : PlacementMode.BottomEdgeAlignedRight
        };
        popup.Closed += (_, _) =>
        {
            if (this.popup != popup) return;
            this.popup = null;
            Content = null;
            focus.Hide();
            sync();
        };
        Content = content;
        this.popup = popup;
        popup.ShowAt(anchor);
        reload();
    }

    private void PinResourceHistory()
    {
        if (Content is not { } content) return;
        focus.Pin();
        inspectorView.History.Metric = content.History.Metric;
        inspectorView.History.RangeIndex = content.History.RangeIndex;
        showDetails();
        this.popup?.Hide();
    }

    private void ToggleTerminalResourceHistory(Guid pane)
    {
        if (settings.Current.ResourceHeader != ResourceHeaderMode.Off ||
            Content is not { History: var history } || !panes.Views.TryGetValue(pane, out var view)) return;
        view.ToggleResourceHistoryPin(history.Metric, history.RangeIndex);
        refreshFooter();
        this.popup?.Hide();
    }

    // Frames the resources content with the shared overlay surface, so its border and shadow match the other overlays.
    // The margin leaves room for the shadow inside the popup window.
    private OverlaySurface CreateResourcesSurface(Control content, bool openAbove)
    {
        var surface = new OverlaySurface
        {
            Margin = new Thickness(16, openAbove ? 20 : 12, 16, openAbove ? 12 : 20), Padding = new Thickness(10), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(0), Background = brushes.Surface, BorderBrush = brushes.Border, Child = content
        };
        if (theme.Appearance is { } appearance)
        {
            surface.Background = Brush.Parse(appearance.Roles.OverlayBackground);
            surface.BorderBrush = Brush.Parse(appearance.Roles.OverlayBorder);
            surface.SetElevation(appearance, upward: openAbove);
        }
        return surface;
    }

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
