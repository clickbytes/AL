using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal enum WorkspaceButtonVariant { Primary, Secondary, Ghost, Danger }
internal enum WorkspaceButtonSize { Normal, Compact }

internal static class WorkspaceButtonStyle
{
    private const int IconSpacing = 6;
    private const double EmphasisHoverBlend = 0.06;
    private const double EmphasisPressedBlend = 0.12;

    internal static Button Create(WorkspaceButtonSize size = WorkspaceButtonSize.Normal)
    {
        var button = new Button();
        WorkspaceStyle.Compact(button);
        if (size == WorkspaceButtonSize.Normal)
        {
            button.Height = WorkspaceStyle.TitleHeight;
            button.Padding = new Thickness(12, 0);
        }
        return button;
    }

    internal static Control WithIcon(TextBlock label, WorkspaceIcon icon) => new StackPanel
    {
        Orientation = Orientation.Horizontal,
        Spacing = IconSpacing,
        Children = { WorkspaceStyle.Icon(icon), label }
    };

    internal static void ApplyTheme(Button button, WorkspaceButtonVariant variant,
        ThemeColors colors, Color border, Color danger)
    {
        var filled = variant is WorkspaceButtonVariant.Primary or WorkspaceButtonVariant.Danger;
        var fill = variant == WorkspaceButtonVariant.Danger ? danger : colors.Focus;
        var background = filled ? fill : Colors.Transparent;
        var hover = filled ? ThemeColors.Blend(fill, colors.Surface, EmphasisHoverBlend) : colors.Hover;
        var pressed = filled ? ThemeColors.Blend(fill, colors.Surface, EmphasisPressedBlend) : colors.Selected;
        var foreground = filled ? OnFill(fill, hover, pressed) : colors.Text;
        var outline = variant == WorkspaceButtonVariant.Ghost ? Colors.Transparent : filled ? fill : border;

        button.Background = new SolidColorBrush(background);
        button.Foreground = new SolidColorBrush(foreground);
        button.BorderBrush = new SolidColorBrush(outline);
        button.BorderThickness = new Thickness(variant == WorkspaceButtonVariant.Ghost ? 0 : 1);
        SetState(button, "PointerOver", hover, foreground, filled ? hover : outline);
        SetState(button, "Pressed", pressed, foreground, filled ? pressed : outline);
        SetState(button, "Disabled", Colors.Transparent, colors.Secondary,
            variant == WorkspaceButtonVariant.Ghost ? Colors.Transparent : border);
    }

    private static Color OnFill(Color normal, Color hover, Color pressed)
    {
        double MinimumContrast(Color text) =>
            Math.Min(ThemeColors.Contrast(text, normal),
                Math.Min(ThemeColors.Contrast(text, hover), ThemeColors.Contrast(text, pressed)));
        return MinimumContrast(Colors.Black) >= MinimumContrast(Colors.White) ? Colors.Black : Colors.White;
    }

    // Fluent renders interaction states in its content presenter using local resources.
    private static void SetState(Button button, string state, Color background, Color foreground, Color border)
    {
        button.Resources["ButtonBackground" + state] = new SolidColorBrush(background);
        button.Resources["ButtonForeground" + state] = new SolidColorBrush(foreground);
        button.Resources["ButtonBorderBrush" + state] = new SolidColorBrush(border);
    }
}
