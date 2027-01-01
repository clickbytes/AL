using Avalonia;
using Avalonia.Animation;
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
    private bool reduced;

    internal QuickAskSurface(IBrush surface, IBrush border)
    {
        Name = "QuickAsk";
        IsVisible = false;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Bottom;
        Margin = new Thickness(12);
        Width = 414;
        Background = surface;
        BorderBrush = border;
        BorderThickness = new Thickness(1);
        Padding = new Thickness(5);
        Child = viewport;
        AutomationProperties.SetName(this, "Ask AL");
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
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
        if (reduced) return;
        // Stay inside the 12 px gap above the status bar during the whole reveal.
        var slide = new TranslateTransform { Y = 10 };
        RenderTransform = slide;
        slide.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = TranslateTransform.YProperty,
                Duration = TimeSpan.FromMilliseconds(185),
                Easing = new CubicEaseOut()
            }
        };
        slide.Y = 0;
    }

    internal void Release()
    {
        IsVisible = false;
        viewport.Content = null;
        RenderTransform = null;
    }
}
