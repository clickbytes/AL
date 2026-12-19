using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal sealed class AlDialogHost : Grid
{
    private readonly Window owner;
    private readonly Control background;
    private readonly Grid overlay = new() { IsVisible = false, Background = new SolidColorBrush(Color.FromArgb(38, 0, 0, 0)) };
    private readonly Border card = new() { HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16), CornerRadius = new CornerRadius(8),
        BoxShadow = BoxShadows.Parse("0 10 32 #60000000") };
    private Window? active;
    private bool dismissOnBackdrop;
    private Action<object?>? complete;
    internal bool IsOpen => active is not null;
    internal string? Title => active?.Title;
    internal Control? Surface => IsOpen ? card : null;
    internal event Action? Changed;

    internal AlDialogHost(Window owner, Control background)
    {
        this.owner = owner;
        this.background = background;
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
        var surface = Color.Parse(theme.Surface);
        card.Background = new SolidColorBrush(surface);
        var field = new SolidColorBrush(InputColor(surface));
        foreach (var key in new[] { "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused" })
            card.Resources[key] = field;
        card.Resources["TextControlForeground"] = Brush.Parse(theme.Text);
        card.Resources["TextControlForegroundFocused"] = Brush.Parse(theme.Text);
        card.Resources["TextControlBorderBrush"] = Brush.Parse(theme.Border);
        card.Resources["TextControlBorderBrushFocused"] = Brush.Parse(theme.Accent);
        card.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(1);
        if (card.Child is ScrollViewer { Content: DockPanel body } && body.Children[0] is TextBlock heading)
            heading.Foreground = Brush.Parse(theme.Text);
    }

    internal static Color InputColor(Color surface)
    {
        static byte Lift(byte channel) => (byte)(channel + Math.Max(1, (255 - channel) / 12));
        static byte SafeLift(byte channel) => channel == 255 ? channel : Lift(channel);
        return Color.FromRgb(SafeLift(surface.R), SafeLift(surface.G), SafeLift(surface.B));
    }

    internal bool Contains(Window dialog) => ReferenceEquals(active, dialog);

    internal Task<T> ShowAsync<T>(Window dialog, TerminalTheme theme, Action? opened = null, bool cancelOutside = false)
    {
        if (IsOpen || dialog.Content is not Control content)
        {
            dialog.Close();
            return Task.FromResult(default(T)!);
        }
        var previous = owner.FocusManager?.GetFocusedElement();
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        dialog.Content = null;
        var heading = new TextBlock { Text = dialog.Title, FontSize = 16, FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse(theme.Text), Margin = new Thickness(20, 16, 20, 0) };
        var body = new DockPanel { Children = { heading, content } };
        DockPanel.SetDock(heading, Dock.Top);
        KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
        card.MaxWidth = double.IsNaN(dialog.Width) ? 400 : dialog.Width;
        card.Child = new ScrollViewer { Content = body };
        if (!double.IsNaN(dialog.Height)) content.MinHeight = Math.Max(0, dialog.Height - 44);
        ApplyTheme(theme);
        Fit();
        active = dialog;
        dismissOnBackdrop = cancelOutside;
        complete = value =>
        {
            active = null;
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
        if (!IsOpen || e.Handled || e.KeyModifiers != KeyModifiers.None) return;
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
