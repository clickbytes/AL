using AL.Session.Contracts;
using Avalonia;
using Avalonia.Input;

namespace AL.Desktop;

/// <summary>What the pointer needs from the view and the keyboard.</summary>
internal sealed class TerminalPointerHooks
{
    public required Func<bool> CanWrite { get; init; }
    public required Func<bool> Pasting { get; init; }
    /// <summary>What the program asked for, read at each event.</summary>
    public required Func<TerminalInputModes> Modes { get; init; }
    public required Action Focus { get; init; }
    /// <summary>The view captures the device, or releases it when the flag is false.</summary>
    public required Action<object, bool> Capture { get; init; }
    /// <summary>Keys that the wheel stands for, sent as if they were typed.</summary>
    public required Func<string, Task> Type { get; init; }
    /// <summary>Releases of buttons that the program still sees as pressed.</summary>
    public required Action<string> Released { get; init; }
    public required Func<Task> Paste { get; init; }
    /// <summary>Copies the selection.</summary>
    public required Func<Task> Copy { get; init; }
    public required Action Redraw { get; init; }
}

/// <summary>
/// The pointer of a terminal: the mouse of a program that asked for it, the wheel, the paste by a right click and the
/// device that drags a selection. A program gets the mouse only from the writer on the live screen, and Shift keeps
/// selection and scrolling in AL.
/// </summary>
internal sealed class TerminalPointer(TerminalSurface surface, TerminalSelection selection,
    TerminalScrollback scrollback, MouseOutbox outbox, PaneFeedback feedback, TerminalPointerHooks hooks)
{
    // A drag over more cells than this looks like an attempt to select text.
    private const int SelectHintDistance = 3;
    private readonly MouseEncoder mouse = new();
    private readonly List<MouseButtonCode> pressed = [];
    private (Guid Host, Guid Session, long Epoch, long Activation) mouseSource;
    private CellPoint pressedCell;
    private CellPoint mouseCell;
    private double programWheel;
    private double textSizeWheel;
    private bool selectHintShown;
    private object? selecting;

    internal bool CtrlWheelZoom { get; set; } = true;
    internal bool RightClickPaste { get; set; }

    private bool ProgramHasMouse => hooks.CanWrite() && scrollback.Offset == 0 && surface.Frame is not null &&
        hooks.Modes().Mouse != TerminalMouse.None;

    /// <summary>The left button starts a selection, and the device that holds it is captured. Needs a frame.</summary>
    internal void StartSelection(Point position, int clicks, object device)
    {
        selection.Press(surface.Cell(position, scrollback.Offset), clicks);
        scrollback.Report(userAction: true);
        selecting = device;
        hooks.Capture(device, true);
        hooks.Redraw();
    }

    internal void DragSelection(Point position, object device)
    {
        if (!selection.Exists || selecting != device ||
            !selection.Drag(surface.Cell(position, scrollback.Offset))) return;
        scrollback.Report(userAction: true);
        hooks.Redraw();
    }

    /// <summary>A button was released that was not for the program and did not paste.</summary>
    internal void FinishSelection(object device)
    {
        if (selection.DropEmpty()) scrollback.Report(userAction: true);
        if (selecting == device)
        {
            if (selection.CopiesOnRelease) _ = hooks.Copy();
            hooks.Capture(device, false);
        }
        hooks.Redraw();
    }

    /// <summary>The capture is gone, so a move no longer drags the selection.</summary>
    internal void EndSelection() => selecting = null;

    /// <summary>Another terminal starts without pressed buttons and without reports that still wait.</summary>
    internal void FollowSource()
    {
        if (mouseSource == scrollback.Identity) return;
        mouseSource = scrollback.Identity;
        pressed.Clear();
        outbox.Clear();
        programWheel = 0;
    }

    /// <returns>True when the event belongs to the program and AL must not act on it.</returns>
    internal bool ForProgram(PointerUpdateKind update, Point position, KeyModifiers modifiers, object device)
    {
        if (surface.Frame is null) return false;
        FollowSource();
        var (kind, button) = update switch
        {
            PointerUpdateKind.LeftButtonPressed => (MouseEventKind.Press, MouseButtonCode.Left),
            PointerUpdateKind.MiddleButtonPressed => (MouseEventKind.Press, MouseButtonCode.Middle),
            PointerUpdateKind.RightButtonPressed => (MouseEventKind.Press, MouseButtonCode.Right),
            PointerUpdateKind.LeftButtonReleased => (MouseEventKind.Release, MouseButtonCode.Left),
            PointerUpdateKind.MiddleButtonReleased => (MouseEventKind.Release, MouseButtonCode.Middle),
            PointerUpdateKind.RightButtonReleased => (MouseEventKind.Release, MouseButtonCode.Right),
            _ => (MouseEventKind.Move, pressed.Count > 0 ? pressed[0] : MouseButtonCode.None)
        };
        var cell = surface.ScreenCell(position);
        var shift = modifiers.HasFlag(KeyModifiers.Shift);
        switch (kind)
        {
            case MouseEventKind.Press:
                // Focus comes first: a click into an inactive pane makes it the writer and is also reported.
                if (!shift && hooks.Modes().Mouse != TerminalMouse.None) hooks.Focus();
                if (shift || !ProgramHasMouse) return pressed.Count > 0;
                if (mouse.Encode(hooks.Modes(), kind, button, cell, modifiers) is not { } press) return true;
                if (selection.Exists)
                {
                    selection.Clear();
                    scrollback.Report(userAction: true);
                    hooks.Redraw();
                }
                pressed.Add(button);
                pressedCell = mouseCell = cell;
                hooks.Capture(device, true);
                outbox.Report(press);
                return true;

            case MouseEventKind.Release:
                if (!pressed.Remove(button)) return pressed.Count > 0;
                if (mouse.Encode(hooks.Modes(), kind, button, cell, modifiers) is { } release) outbox.Report(release);
                if (pressed.Count == 0) hooks.Capture(device, false);
                return true;

            default:
                if (pressed.Count == 0 && (shift || selecting is not null || !ProgramHasMouse)) return false;
                mouseCell = cell;
                if (mouse.Encode(hooks.Modes(), kind, button, cell, modifiers) is { } move) outbox.Move(move);
                if (button != MouseButtonCode.Left) return pressed.Count > 0;
                var dragged = Math.Max(
                    Math.Abs(cell.Row - pressedCell.Row), Math.Abs(cell.Column - pressedCell.Column));
                if (!selectHintShown && modifiers == KeyModifiers.None && dragged > SelectHintDistance)
                {
                    selectHintShown = true;
                    feedback.Announce("Hold Shift to select text", duration: TimeSpan.FromSeconds(4));
                }
                return true;
        }
    }

    // Lost capture and lost focus never leave a button down in the program.
    internal void ReleaseButtons()
    {
        if (pressed.Count == 0) return;
        FollowSource();
        var modes = hooks.Modes();
        foreach (var button in pressed)
            if (mouse.Encode(modes, MouseEventKind.Release, button, mouseCell, KeyModifiers.None) is { } release)
                outbox.Add(release);
        pressed.Clear();
        // Inside a paste they wait like every other report.
        if (!hooks.Pasting() && outbox.Take() is { } releases) hooks.Released(releases);
    }

    // Shift+right click stays the way to the pane menu.
    internal bool IsPasteClick(MouseButton button, KeyModifiers modifiers) =>
        RightClickPaste && surface.Frame is not null && button == MouseButton.Right &&
        !modifiers.HasFlag(KeyModifiers.Shift);

    internal void PasteByRightClick()
    {
        if (hooks.CanWrite()) _ = hooks.Paste();
        else feedback.Announce("Read-only");
    }

    /// <summary>A wheel that was turned partly is forgotten.</summary>
    internal void ForgetWheel() => textSizeWheel = 0;

    /// <summary>The wheel scrolls the view, goes to the program or, with Ctrl, changes the text size.</summary>
    /// <param name="textSize">Null when nothing changes the text size, and Ctrl+wheel then scrolls.</param>
    internal void Wheel(Vector delta, KeyModifiers modifiers, Point position, Action<TerminalTextSizeAction>? textSize)
    {
        if (CtrlWheelZoom && modifiers == KeyModifiers.Control && delta.Y != 0 && textSize is not null)
        {
            var steps = TerminalInput.ConsumeWheelSteps(delta.Y, ref textSizeWheel);
            if (steps != 0)
            {
                var action = steps > 0 ? TerminalTextSizeAction.Increase : TerminalTextSizeAction.Decrease;
                for (var i = 0; i < Math.Abs(steps); i++)
                    textSize(action);
            }
            return;
        }
        textSizeWheel = 0;
        if (WheelForProgram(delta, modifiers, position)) return;
        // Some platforms turn the wheel sideways while Shift is down.
        scrollback.Scroll(
            (int)Math.Round((delta.Y == 0 && modifiers.HasFlag(KeyModifiers.Shift) ? delta.X : delta.Y) * 3));
    }

    private bool WheelForProgram(Vector delta, KeyModifiers modifiers, Point position)
    {
        FollowSource();
        if (!hooks.CanWrite() || surface.Frame is not { } frame || scrollback.Offset != 0 ||
            modifiers.HasFlag(KeyModifiers.Shift) || delta.Y == 0) return false;
        var modes = hooks.Modes();
        if (modes.Mouse == TerminalMouse.None && !frame.Alternate) return false;
        var steps = TerminalInput.ConsumeWheelSteps(delta.Y, ref programWheel);
        if (modes.Mouse == TerminalMouse.None)
        {
            if (MouseEncoder.WheelArrows(steps, frame.ApplicationCursor) is { } arrows) _ = hooks.Type(arrows);
            return true;
        }
        var button = steps > 0 ? MouseButtonCode.WheelUp : MouseButtonCode.WheelDown;
        var cell = surface.ScreenCell(position);
        for (var step = 0; step < Math.Abs(steps); step++)
            if (mouse.Encode(modes, MouseEventKind.Press, button, cell, modifiers) is { } report)
                outbox.Report(report);
        return true;
    }
}
