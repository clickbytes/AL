using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>A workspace overlay. Only the editor moves between this viewport and the dock.</summary>
internal sealed class QuickAskSurface : OverlaySurface
{
    private readonly ScrollViewer viewport = new()
    {
        Name = "QuickAskViewport",
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    private bool reduced, compact;
    private Size available;

    internal QuickAskSurface(IBrush surface, IBrush border)
    {
        Name = "QuickAsk";
        IsVisible = false;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Bottom;
        Margin = new Thickness(12);
        Background = surface;
        BorderBrush = border;
        BorderThickness = new Thickness(1);
        Padding = new Thickness(5);
        Child = viewport;
        AutomationProperties.SetName(this, "Ask AL");
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
    }

    internal Control CreateLayer()
    {
        // Clip the moving card above the status bar, leaving the launcher clickable throughout.
        var layer = new Grid { ClipToBounds = true, Margin = new Thickness(0, 0, 0, WorkspaceStyle.BarHeight) };
        layer.Children.Add(this);
        layer.SizeChanged += (_, _) =>
        {
            available = layer.Bounds.Size;
            Fit();
        };
        return layer;
    }

    internal void SetCaptureLayout(bool value)
    {
        if (compact == value) return;
        compact = value;
        viewport.Offset = default;
        Fit();
    }

    private void Fit()
    {
        if (available.Width <= 0 || available.Height <= 0) return;
        var width = Math.Max(1, available.Width - Margin.Left - Margin.Right);
        var height = Math.Max(1, available.Height - Margin.Top - Margin.Bottom);
        Width = Math.Min(width, Math.Max(520, available.Width * .8));
        MaxHeight = Math.Min(height, Math.Max(420, available.Height * .72));
        // Let larger fonts and wrapping take the space they need within the viewport.
        var captureHeight = (available.Height + WorkspaceStyle.BarHeight) * .2;
        var reviewHeight = Math.Max(captureHeight + 110, Math.Clamp(available.Height * .42, 270, 380));
        MinHeight = Math.Min(MaxHeight, compact ? captureHeight : reviewHeight);
    }

    internal void ApplyAppearance(ResolvedAppearance appearance)
    {
        reduced = appearance.ReducedEffects;
        if (reduced) RenderTransform = null;
        SetElevation(appearance, floating: true);
    }

    internal void Reveal(AssistantPanel panel)
    {
        viewport.Content = panel;
        viewport.Offset = default;
        IsVisible = true;
        if (reduced || TopLevel.GetTopLevel(this) is not { } host) return;
        // The editor can change height when recording starts. Travel from the lower edge of the
        // clipped layer using the current layout, without changing the terminal grid.
        var slide = new TranslateTransform { Y = host.Bounds.Height };
        RenderTransform = slide;
        var ease = new CubicEaseOut();
        TimeSpan? start = null;
        void Frame(TimeSpan now)
        {
            if (RenderTransform != slide || !IsEffectivelyVisible) return;
            if (Bounds.Height <= 0) { host.RequestAnimationFrame(Frame); return; }
            start ??= now;
            var progress = (now - start.Value).TotalMilliseconds / 280;
            if (progress >= 1)
            {
                RenderTransform = null;
                return;
            }
            slide.Y = (Bounds.Height + Margin.Bottom) * (1 - ease.Ease(progress));
            host.RequestAnimationFrame(Frame);
        }
        host.RequestAnimationFrame(Frame);
    }

    internal void Release()
    {
        IsVisible = false;
        viewport.Content = null;
        SetCaptureLayout(false);
        RenderTransform = null;
    }
}
