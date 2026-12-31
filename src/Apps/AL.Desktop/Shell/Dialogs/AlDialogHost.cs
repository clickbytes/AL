using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal sealed class AlDialogHost : Grid
{
    private readonly Window owner;
    private readonly Control background;
    private ResolvedAppearance? currentAppearance;
    private readonly IBrush backdrop = new SolidColorBrush(Color.FromArgb(38, 0, 0, 0));
    private readonly Grid overlay = new() { IsVisible = false };
    private Control? inPlace;
    private readonly OverlaySurface card = new() { HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16), CornerRadius = new CornerRadius(0),
        BorderThickness = new Thickness(1) };
    private Window? active;
    private bool dismissOnBackdrop;
    private Action<object?>? complete;
    private Action<KeyEventArgs>? activeKeyDown;
    internal bool IsOpen => active is not null;
    internal string? Title => active?.Title;
    internal Control? Surface => IsOpen ? inPlace ?? card : null;
    internal event Action? Changed;

    internal AlDialogHost(Window owner, Control background)
    {
        this.owner = owner;
        this.background = background;
        overlay.Background = backdrop;
        overlay.Children.Add(card);
        Children.Add(background);
        Children.Add(overlay);
        overlay.PointerPressed += (_, e) =>
        {
            if (!ReferenceEquals(e.Source, overlay)) return;
            e.Handled = true;
            if (dismissOnBackdrop) Cancel();
        };
        owner.Closed += (_, _) => Cancel();
        owner.AddHandler(KeyDownEvent, HandleKey, RoutingStrategies.Tunnel);
        SizeChanged += (_, _) => Fit();
    }

    private void Fit()
    {
        card.Width = Math.Min(card.MaxWidth, Math.Max(0, Bounds.Width - 32));
        card.MaxHeight = Math.Max(0, Bounds.Height - 32);
    }

    internal void ApplyTheme(TerminalTheme theme)
    {
        var colors = new ThemeColors(theme);
        card.Background = new SolidColorBrush(colors.Surface);
        card.BorderBrush = Brush.Parse(theme.Border);
        card.Resources["ControlCornerRadius"] = new CornerRadius(0);
        card.Resources["OverlayCornerRadius"] = new CornerRadius(0);
        colors.ApplyFields(card.Resources);
        card.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(1);
        ApplyButtonTheme(colors, Color.Parse(theme.Border));
        if (card.Child is ScrollEdgeShadows { Scrollable: ScrollViewer { Content: DockPanel body } } && body.Children[0] is Border titleBar &&
            titleBar.Child is TextBlock heading)
        {
            titleBar.BorderBrush = card.BorderBrush;
            heading.Foreground = Brush.Parse(theme.Text);
        }
        if (currentAppearance is { } appearance) ApplyAppearance(appearance);
    }

    internal void ApplyAppearance(ResolvedAppearance appearance)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        currentAppearance = appearance;
        var roles = appearance.Roles;
        card.Background = Brush.Parse(roles.OverlayBackground);
        card.BorderBrush = Brush.Parse(roles.OverlayBorder);
        card.SetElevation(appearance);
        card.BorderThickness = new Thickness(appearance.ReducedEffects ? 2 : 1);
        card.Resources["ControlCornerRadius"] = new CornerRadius(0);
        card.Resources["OverlayCornerRadius"] = new CornerRadius(0);
        if (card.Child is ScrollEdgeShadows { Scrollable: ScrollViewer { Content: DockPanel body } } && body.Children[0] is Border titleBar &&
            titleBar.Child is TextBlock heading)
        {
            titleBar.BorderBrush = card.BorderBrush;
            heading.Foreground = Brush.Parse(roles.Text);
        }
    }

    private void ApplyButtonTheme(ThemeColors colors, Color border)
    {
        if (card.Child is null) return;
        foreach (var button in card.GetLogicalDescendants().OfType<Button>())
            if (button.GetValue(WorkspaceButtonStyle.VariantProperty) is { } variant and not WorkspaceButtonVariant.Ghost)
                WorkspaceButtonStyle.ApplyTheme(button, variant, colors, border, colors.Danger);
    }

    internal static Color InputColor(Color surface) => ThemeColors.FieldFor(surface);

    internal bool Contains(Window dialog) => ReferenceEquals(active, dialog);

    // Keep the modal input boundary and the original focus target during in-place input.
    internal void PresentInPlace(Window dialog, Control? surface)
    {
        if (!Contains(dialog) || inPlace == surface) return;
        if (inPlace is not null) overlay.Children.Remove(inPlace);
        inPlace = surface;
        card.IsVisible = surface is null;
        overlay.Background = surface is null ? backdrop : Brushes.Transparent;
        if (surface is null) return;
        KeyboardNavigation.SetTabNavigation(surface, KeyboardNavigationMode.Cycle);
        overlay.Children.Add(surface);
    }

    internal Task<T> ShowAsync<T>(Window dialog, TerminalTheme theme, Action? opened = null, bool cancelOutside = false,
        Action<KeyEventArgs>? keyDown = null)
    {
        if (IsOpen || dialog.Content is not Control content)
        {
            dialog.Close();
            return Task.FromResult(default(T)!);
        }
        var previous = owner.FocusManager?.GetFocusedElement();
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        dialog.Content = null;
        var titleBar = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(18, 8),
            Child = new TextBlock { Text = dialog.Title, FontSize = 16, FontWeight = FontWeight.SemiBold }
        };
        var body = new DockPanel { Children = { titleBar, content } };
        DockPanel.SetDock(titleBar, Dock.Top);
        KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
        card.MaxWidth = double.IsNaN(dialog.Width) ? 400 : dialog.Width;
        card.Child = new ScrollEdgeShadows(new ScrollViewer { Content = body });
        if (!double.IsNaN(dialog.Height)) content.MinHeight = Math.Max(0, dialog.Height - 44);
        ApplyTheme(theme);
        Fit();
        active = dialog;
        dismissOnBackdrop = cancelOutside;
        complete = value =>
        {
            PresentInPlace(dialog, null);
            active = null;
            activeKeyDown = null;
            complete = null;
            card.Child = null;
            card.IsVisible = false;
            overlay.IsVisible = false;
            background.IsEnabled = true;
            Changed?.Invoke();
            if (previous is Control { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } control &&
                control.IsAttachedToVisualTree()) control.Focus();
            result.TrySetResult(value is T typed ? typed : default!);
            dialog.Close();
        };
        background.IsEnabled = false;
        activeKeyDown = keyDown;
        overlay.IsVisible = true;
        card.IsVisible = true;
        Changed?.Invoke();
        owner.UpdateLayout();
        Dispatcher.UIThread.Post(() =>
        {
            if (!Contains(dialog)) return;
            var controls = card.GetVisualDescendants().OfType<Control>()
                .Where(c => c.Focusable && c.IsEffectivelyEnabled && c.IsEffectivelyVisible);
            (controls.OfType<TextBox>().FirstOrDefault() as Control ??
                controls.OfType<Button>().FirstOrDefault(b => b.IsCancel) ?? controls.FirstOrDefault())?.Focus();
            opened?.Invoke();
        }, DispatcherPriority.Loaded);
        return result.Task;
    }

    internal void Close(Window dialog, object? result = null)
    {
        if (Contains(dialog)) complete?.Invoke(result);
    }

    internal void Cancel() => complete?.Invoke(null);

    private void HandleKey(object? sender, KeyEventArgs e)
    {
        if (!IsOpen || e.Handled) return;
        activeKeyDown?.Invoke(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel();
        }
        else if (e.Key == Key.Enter && owner.FocusManager?.GetFocusedElement() is not (Button or TextBox { AcceptsReturn: true } or ComboBox))
        {
            var button = card.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsDefault && b.IsEffectivelyEnabled && b.IsEffectivelyVisible);
            if (button is null) return;
            e.Handled = true;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
    }

    internal static AlDialogHost For(Window window) => (AlDialogHost)window.Content!;
}
