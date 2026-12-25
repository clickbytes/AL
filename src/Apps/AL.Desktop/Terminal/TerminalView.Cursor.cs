using Avalonia.Threading;

namespace AL.Desktop;

// The blink of this terminal's cursor. The timer runs only while a cursor that blinks is on screen, and it redraws
// only this view.
internal sealed partial class TerminalView
{
    private CursorPreference cursorPreference;
    private DispatcherTimer? blink;
    private bool cursorHidden;

    internal CursorPreference CursorPreference
    {
        get => cursorPreference;
        set
        {
            if (cursorPreference == value) return;
            cursorPreference = value;
            FollowCursor();
            InvalidateVisual();
        }
    }

    internal bool CursorIsBlinking => blink?.IsEnabled == true;

    private CursorShape? DrawnCursor => cursorHidden ? null : ChooseCursor().Shape;

    private (CursorShape Shape, bool Blinks) ChooseCursor() =>
        CursorAppearance.Choose(cursorPreference, frame, IsFocused, ColorTheme.Name == "Contrast");

    // New output and a change of focus show the cursor again.
    private void FollowCursor()
    {
        cursorHidden = false;
        if (VisualRoot is null || frame is not { CursorVisible: true } || !ChooseCursor().Blinks)
        {
            blink?.Stop();
            return;
        }
        if (blink is null)
        {
            blink = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(530) };
            blink.Tick += (_, _) =>
            {
                cursorHidden = !cursorHidden;
                InvalidateVisual();
            };
        }
        blink.Stop();
        blink.Start();
    }
}
