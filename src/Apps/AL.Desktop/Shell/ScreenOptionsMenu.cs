using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

// Keep native flyout keyboard navigation, popup dismissal and menu automation.
internal sealed class ScreenOptionsMenu(ThemeColors colors, ResolvedAppearance? appearance = null) : MenuFlyout
{
    protected override Control CreatePresenter()
    {
        var presenter = (MenuFlyoutPresenter)base.CreatePresenter();
        presenter.Background = appearance is null ? new SolidColorBrush(colors.Surface) : Brush.Parse(appearance.Roles.OverlayBackground);
        presenter.BorderBrush = appearance is null ? new SolidColorBrush(colors.Secondary) : Brush.Parse(appearance.Roles.OverlayBorder);
        presenter.BorderThickness = new Thickness(1);
        // MenuFlyoutPresenter has no BoxShadow property. Keep the native presenter
        // and keyboard behavior, with the resolved outline as the raised-surface cue.
        presenter.Foreground = new SolidColorBrush(colors.Text);
        if (appearance is null) presenter.BorderBrush = new SolidColorBrush(colors.Secondary);
        presenter.CornerRadius = new CornerRadius(0);
        presenter.MinWidth = 232;
        var resources = presenter.Resources;
        resources["OverlayCornerRadius"] = new CornerRadius(0);
        resources["ControlCornerRadius"] = new CornerRadius(0);
        resources["MenuFlyoutPresenterBackground"] = presenter.Background;
        resources["MenuFlyoutPresenterBorderBrush"] = presenter.BorderBrush;
        resources["MenuFlyoutItemForeground"] = presenter.Foreground;
        resources["MenuFlyoutItemForegroundDisabled"] = new SolidColorBrush(colors.Secondary);
        foreach (var state in new[] { "PointerOver", "Pressed" })
        {
            resources["MenuFlyoutItemBackground" + state] = new SolidColorBrush(colors.Selected);
            resources["MenuFlyoutItemForeground" + state] = presenter.Foreground;
        }
        return presenter;
    }

    internal void Section(string title)
    {
        if (Items.Count > 0) Items.Add(new Separator());
        Items.Add(new MenuItem
        {
            Header = new TextBlock
            {
                Text = title, FontSize = WorkspaceStyle.FontSize, FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(colors.Focus)
            },
            IsEnabled = false, Focusable = false, IsHitTestVisible = false
        });
    }

    internal MenuItem AddAction(string title, WorkspaceIcon icon, bool enabled = true)
    {
        var item = new MenuItem
        {
            Header = title, Icon = WorkspaceStyle.Icon(icon), IsEnabled = enabled,
            CornerRadius = new CornerRadius(0), FontSize = WorkspaceStyle.FontSize
        };
        Items.Add(item);
        return item;
    }
}
