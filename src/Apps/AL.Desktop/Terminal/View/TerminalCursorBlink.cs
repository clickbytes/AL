using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>
/// The blink of one terminal's cursor. The timer runs only while a cursor that blinks is on screen, and it redraws
/// only that terminal.
/// </summary>
internal sealed class TerminalCursorBlink(TerminalSurface surface, Func<bool> focused, Func<bool> attached,
    Action redraw)
{
    private CursorPreference preference;
    private DispatcherTimer? timer;
    private bool hidden;

    internal CursorPreference Preference
    {
        get => preference;
        set
        {
            if (preference == value) return;
            preference = value;
            Follow();
            redraw();
        }
    }

    internal bool IsBlinking => timer?.IsEnabled == true;

    /// <summary>The cursor to draw now, or null while the blink hides it.</summary>
    internal CursorShape? Shown => hidden ? null : Choose().Shape;

    private (CursorShape Shape, bool Blinks) Choose() =>
        CursorAppearance.Choose(preference, surface.Frame, focused(), surface.Theme.Name == "Contrast");

    // New output and a change of focus show the cursor again.
    internal void Follow()
    {
        hidden = false;
        if (!attached() || surface.Frame is not { CursorVisible: true } || !Choose().Blinks)
        {
            timer?.Stop();
            return;
        }
        if (timer is null)
        {
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(530) };
            timer.Tick += (_, _) =>
            {
                hidden = !hidden;
                redraw();
            };
        }
        timer.Stop();
        timer.Start();
    }

    internal void Stop()
    {
        timer?.Stop();
        hidden = false;
    }
}
