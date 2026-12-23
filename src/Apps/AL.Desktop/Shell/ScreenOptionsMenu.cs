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
        presenter.Background = PopupChrome.Background(appearance, colors);
        presenter.BorderBrush = PopupChrome.OutlineBrush(appearance, colors);
        presenter.BorderThickness = PopupChrome.Outline;
        // The shadow sits on the template's LayoutRoot border, not on the presenter, so the native
        // presenter and its keyboard behavior stay intact.
        PopupChrome.Elevate(presenter, appearance);
        presenter.Foreground = new SolidColorBrush(colors.Text);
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

    // A title with an account name can be long, and a plain header reads its underscores as access keys.
    internal static void ShowTrimmed(MenuItem item, string title)
    {
        item.Header = new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 360 };
        ToolTip.SetTip(item, title);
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
