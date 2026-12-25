using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>
/// Closing a window ends nothing. When the last one closes while terminals run, AL says so, until the person asks it
/// to stop.
/// </summary>
internal static class RunningTerminalsNotice
{
    /// <summary>
    /// Only for the app that a person started: a probe or a preview closes its windows on its own.
    /// </summary>
    /// <param name="closing">The windows that close together with this one.</param>
    internal static bool IsLastWindow(Window window, IReadOnlyList<Window> closing) =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime
        { Args: null or [] } desktop &&
        !desktop.Windows.Any(other => !ReferenceEquals(other, window) && other.IsVisible && !closing.Contains(other) &&
            other is TerminalWindow or PaneWorkspaceWindow);

    internal static bool Silenced => DesktopPreferencesStore.Open().ReadForStart().Preferences.SilenceRunningNotice;

    /// <returns>True when the window may close.</returns>
    /// <param name="systemShutsDown">Cancelled when the operating system shuts down, which answers the question.</param>
    internal static async Task<bool> ShowAsync(Window owner, TerminalTheme theme, int running,
        Action<string, NoticeSeverity> notify, CancellationToken systemShutsDown)
    {
        var host = AlDialogHost.For(owner);
        // A question that is still open is answered with Cancel, so that nothing of it happens.
        host.Cancel();
        var silence = new CheckBox { Content = "Do not show again", Foreground = Brush.Parse(theme.Text), FontSize = 13 };
        var cancel = WorkspaceButtonStyle.CreateThemed("Cancel", WorkspaceButtonVariant.Secondary, theme);
        var accept = WorkspaceButtonStyle.CreateThemed("Close window", WorkspaceButtonVariant.Primary, theme);
        cancel.IsCancel = true;
        accept.IsDefault = true;
        cancel.MinWidth = accept.MinWidth = WorkspaceButtonStyle.ActionMinWidth;
        var dialog = new Window
        {
            Title = "Close window?", Width = 400, SizeToContent = SizeToContent.Height, CanResize = false,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brush.Parse(theme.Surface),
            Content = new StackPanel
            {
                Margin = new Thickness(18), Spacing = 16,
                Children =
                {
                    new TextBlock
                    {
                        Text = running == 1 ? "1 terminal keeps running. Open AL to return to it."
                            : $"{running} terminals keep running. Open AL to return to them.",
                        TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse(theme.Text), FontSize = 13
                    },
                    silence,
                    new StackPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Right, Orientation = Orientation.Horizontal, Spacing = 8,
                        Children = { cancel, accept }
                    }
                }
            }
        };
        cancel.Click += (_, _) => host.Close(dialog);
        accept.Click += (_, _) => host.Close(dialog, true);
        var answer = host.ShowAsync<bool>(dialog, theme, () => accept.Focus());
        // The shutdown is reported on the interface thread, which is where the token is cancelled.
        using var released = systemShutsDown.Register(() => host.Close(dialog, true));
        if (!await answer) return false;
        if (silence.IsChecked == true) Silence(notify);
        return true;
    }

    private static void Silence(Action<string, NoticeSeverity> notify)
    {
        try { DesktopPreferencesStore.Open().Update(current => current with { SilenceRunningNotice = true }); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            notify("The choice could not be saved, so AL will ask again.", NoticeSeverity.Warning);
        }
    }
}
