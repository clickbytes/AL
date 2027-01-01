using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace AL.Desktop;

// Appearance of native popups (menus, flyouts and dropdowns): frame, corners and elevation only.
// Keyboard handling, dismissal and automation stay with the native controls.
internal static class PopupChrome
{
    // Shared outline brush used by the global popup styles. SetOutline updates it when the theme changes.
    private static readonly SolidColorBrush outline = new(Color.Parse(TerminalTheme.Carbon.Roles.OverlayBorder));
    // Appearance of the main window; menus created without their own appearance (such as the pane actions menu) follow it.
    internal static ResolvedAppearance? Current { get; set; }
    internal static readonly Thickness Outline = new(1);
    internal static readonly CornerRadius Square = new(0);

    // The popup host clips to its content, so the shadow needs room on the right and bottom.
    // Spike result (Avalonia 11.3.8, headless and Win32): with this margin and an unclipped
    // presenter, a 12 px blur shows below the box; without the margin it is cut off.
    private static readonly Thickness ShadowRoom = new(0, 0, 12, 16);
    private const byte ShadowAlpha = 0x80;
    private const string ComboBoxBorderKey = "ComboBoxDropDownBorderBrush";

    // Installs the shared popup look for native ContextMenu and ComboBox dropdowns. The ComboBox dropdown
    // border is a template binding, which a style setter cannot override, so it reads the shared resource.
    // Its corners already follow the window's OverlayCornerRadius (zero in AlWindow).
    internal static void Install(Application application)
    {
        application.Styles.Add(new Style(selector => selector.OfType<ContextMenu>())
        {
            Setters =
            {
                new Setter(TemplatedControl.BorderThicknessProperty, Outline),
                new Setter(TemplatedControl.CornerRadiusProperty, Square),
                new Setter(TemplatedControl.BorderBrushProperty, outline),
            }
        });
        application.Resources[ComboBoxBorderKey] = outline;
    }

    // Called by the window when its theme changes, so every shared popup outline follows the theme.
    internal static void SetOutline(TerminalTheme theme) =>
        outline.Color = Color.Parse(theme.Roles.OverlayBorder);

    internal static IBrush Background(ResolvedAppearance? appearance, ThemeColors colors) =>
        appearance is null ? new SolidColorBrush(colors.Surface) : Brush.Parse(appearance.Roles.OverlayBackground);

    internal static IBrush OutlineBrush(ResolvedAppearance? appearance, ThemeColors colors) =>
        appearance is null ? new SolidColorBrush(colors.Secondary) : Brush.Parse(appearance.Roles.OverlayBorder);

    // Adds the raised-surface shadow to a menu or flyout presenter. Spike result: the shadow draws only when
    // the presenter does not clip, has margin room, and the template root is named LayoutRoot (Flyout, MenuFlyout).
    // Reduced effects keep the flat frame.
    internal static void Elevate(TemplatedControl presenter, ResolvedAppearance? appearance)
    {
        if (appearance?.ReducedEffects == true) return;
        presenter.ClipToBounds = false;
        presenter.Margin = ShadowRoom;
        var shadow = Shadow(appearance);
        presenter.TemplateApplied += (_, _) =>
        {
            if (presenter.GetVisualDescendants().OfType<Border>().FirstOrDefault(border => border.Name == "LayoutRoot") is { } root)
                root.BoxShadow = shadow;
        };
    }

    private static BoxShadows Shadow(ResolvedAppearance? appearance)
    {
        var color = Color.Parse(appearance?.Roles.OverlayShadow ?? "#000000");
        return BoxShadows.Parse($"0 4 12 0 {Color.FromArgb(ShadowAlpha, color.R, color.G, color.B)}");
    }
}

// Menu flyout with the shared square outline and elevation; keeps the native presenter and its keyboard behaviour.
internal sealed class ChromedMenuFlyout(ResolvedAppearance? appearance = null) : MenuFlyout
{
    protected override Control CreatePresenter()
    {
        var presenter = (MenuFlyoutPresenter)base.CreatePresenter();
        presenter.BorderThickness = PopupChrome.Outline;
        presenter.CornerRadius = PopupChrome.Square;
        PopupChrome.Elevate(presenter, appearance ?? PopupChrome.Current);
        return presenter;
    }
}
