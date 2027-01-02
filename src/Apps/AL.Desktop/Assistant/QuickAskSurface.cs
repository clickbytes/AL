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
    private FontFamily? terminalFont;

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
        var windowHeight = available.Height + WorkspaceStyle.BarHeight;
        MaxHeight = height;
        MinHeight = compact ? Math.Min(height, windowHeight * .2) : 0;
        Height = compact ? double.NaN : Math.Min(height, windowHeight * .9);
        // Give the transcript a finite viewport. In a short window the entire card can scroll.
        viewport.VerticalScrollBarVisibility = compact || Height < 460
            ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
    }

    internal void ApplyAppearance(ResolvedAppearance appearance)
    {
        terminalFont = new FontFamily(appearance.TerminalFamily);
        if (viewport.Content is AssistantPanel panel) panel.SetTerminalFont(terminalFont);
        reduced = appearance.ReducedEffects;
        if (reduced) RenderTransform = null;
        SetElevation(appearance, floating: true);
    }

    internal void Reveal(AssistantPanel panel)
    {
        viewport.Content = panel;
        if (terminalFont is not null) panel.SetTerminalFont(terminalFont);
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
