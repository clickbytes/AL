using AL.Session.Contracts;
using Avalonia;
using Avalonia.Input;

namespace AL.Desktop;

/// <summary>
/// The mouse of a program that asked for it. It gets the mouse only from the writer on the live screen, and Shift
/// keeps selection and scrolling in AL.
/// </summary>
internal sealed partial class TerminalView
{
    // A drag over more cells than this looks like an attempt to select text.
    private const int SelectHintDistance = 3;
    private readonly MouseEncoder mouse = new();
    private readonly List<MouseButtonCode> pressed = [];
    private MouseOutbox? mouseOutbox;
    private (Guid Host, Guid Session, long Epoch, long Activation) mouseSource;
    private CellPoint pressedCell;
    private CellPoint mouseCell;
    private double programWheel;
    private bool selectHintShown;

    private MouseOutbox Outbox => mouseOutbox ??= new(text => Input?.Invoke(text) ?? Task.CompletedTask);

    private bool ProgramHasMouse => CanWrite && historyOffset == 0 && frame is not null &&
        InputModes.Mouse != TerminalMouse.None;

    private void FollowMouseSource()
    {
        if (mouseSource == sourceId) return;
        mouseSource = sourceId;
        pressed.Clear();
        mouseOutbox?.Clear();
        programWheel = 0;
    }

    /// <returns>True when the event belongs to the program and AL must not act on it.</returns>
    private bool PointerForProgram(PointerEventArgs e)
    {
        if (frame is null) return false;
        FollowMouseSource();
        var point = e.GetCurrentPoint(this);
        var (kind, button) = point.Properties.PointerUpdateKind switch
        {
            PointerUpdateKind.LeftButtonPressed => (MouseEventKind.Press, MouseButtonCode.Left),
            PointerUpdateKind.MiddleButtonPressed => (MouseEventKind.Press, MouseButtonCode.Middle),
            PointerUpdateKind.RightButtonPressed => (MouseEventKind.Press, MouseButtonCode.Right),
            PointerUpdateKind.LeftButtonReleased => (MouseEventKind.Release, MouseButtonCode.Left),
            PointerUpdateKind.MiddleButtonReleased => (MouseEventKind.Release, MouseButtonCode.Middle),
            PointerUpdateKind.RightButtonReleased => (MouseEventKind.Release, MouseButtonCode.Right),
            _ => (MouseEventKind.Move, pressed.Count > 0 ? pressed[0] : MouseButtonCode.None)
        };
        var cell = ScreenCell(point.Position);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        switch (kind)
        {
            case MouseEventKind.Press:
                // Focus comes first: a click into an inactive pane makes it the writer and is also reported.
                if (!shift && InputModes.Mouse != TerminalMouse.None) Focus();
                if (shift || !ProgramHasMouse) return pressed.Count > 0;
                if (mouse.Encode(InputModes, kind, button, cell, e.KeyModifiers) is not { } press) return true;
                if (selection is not null)
                {
                    selection = null;
                    UpdateFeedback(userAction: true);
                    InvalidateVisual();
                }
                pressed.Add(button);
                pressedCell = mouseCell = cell;
                e.Pointer.Capture(this);
                Outbox.Report(press);
                return true;

            case MouseEventKind.Release:
                if (!pressed.Remove(button)) return pressed.Count > 0;
                if (mouse.Encode(InputModes, kind, button, cell, e.KeyModifiers) is { } release) Outbox.Report(release);
                if (pressed.Count == 0) e.Pointer.Capture(null);
                return true;

            default:
                if (pressed.Count == 0 && (shift || selectingPointer is not null || !ProgramHasMouse)) return false;
                mouseCell = cell;
                if (mouse.Encode(InputModes, kind, button, cell, e.KeyModifiers) is { } move) Outbox.Move(move);
                if (button != MouseButtonCode.Left) return pressed.Count > 0;
                if (!selectHintShown && e.KeyModifiers == KeyModifiers.None && Math.Max(
                    Math.Abs(cell.Row - pressedCell.Row), Math.Abs(cell.Column - pressedCell.Column)) > SelectHintDistance)
                {
                    selectHintShown = true;
                    Feedback.Announce("Hold Shift to select text", duration: TimeSpan.FromSeconds(4));
                }
                return true;
        }
    }

    /// <summary>
    /// Releases of buttons that the program still sees as pressed. They also go out while a dialog blocks input.
    /// </summary>
    internal event Func<string, Task>? ButtonsReleased;

    // Lost capture and lost focus never leave a button down in the program.
    private void ReleaseProgramButtons()
    {
        if (pressed.Count == 0) return;
        FollowMouseSource();
        foreach (var button in pressed)
            if (mouse.Encode(InputModes, MouseEventKind.Release, button, mouseCell, KeyModifiers.None) is { } release)
                Outbox.Add(release);
        pressed.Clear();
        // Inside a paste they wait like every other report.
        if (!Pasting && Outbox.Take() is { } releases) _ = ButtonsReleased?.Invoke(releases);
    }

    private bool WheelForProgram(PointerWheelEventArgs e)
    {
        FollowMouseSource();
        if (!CanWrite || frame is null || historyOffset != 0 || e.KeyModifiers.HasFlag(KeyModifiers.Shift) ||
            e.Delta.Y == 0) return false;
        var modes = InputModes;
        if (modes.Mouse == TerminalMouse.None && !frame.Alternate) return false;
        var steps = TerminalInput.ConsumeWheelSteps(e.Delta.Y, ref programWheel);
        if (modes.Mouse == TerminalMouse.None)
        {
            if (MouseEncoder.WheelArrows(steps, frame.ApplicationCursor) is { } arrows) _ = DispatchInputAsync(arrows);
            return true;
        }
        var button = steps > 0 ? MouseButtonCode.WheelUp : MouseButtonCode.WheelDown;
        var cell = ScreenCell(e.GetPosition(this));
        for (var step = 0; step < Math.Abs(steps); step++)
            if (mouse.Encode(modes, MouseEventKind.Press, button, cell, e.KeyModifiers) is { } report)
                Outbox.Report(report);
        return true;
    }

    private CellPoint ScreenCell(Point position) => new(
        Math.Clamp((int)((position.Y - TerminalGrid.Inset) / metrics.CellHeight), 0, frame!.Rows - 1),
        Math.Clamp((int)((position.X - TerminalGrid.Inset) / metrics.CellWidth), 0, frame.Columns - 1));
}
