using AL.Desktop;
using AL.Session.Contracts;
using Avalonia.Input;

internal static class TerminalMouseChecks
{
    internal static void Run()
    {
        var sgr = new TerminalInputModes(0, TerminalMouse.Buttons, true);
        var legacy = sgr with { SgrMouse = false };
        string? Send(TerminalInputModes modes, MouseEventKind kind, MouseButtonCode button, int row = 1, int column = 2,
            KeyModifiers modifiers = KeyModifiers.None) =>
            new MouseEncoder().Encode(modes, kind, button, new(row, column), modifiers);

        Equal("\e[<0;3;2M", Send(sgr, MouseEventKind.Press, MouseButtonCode.Left));
        Equal("\e[<1;3;2M", Send(sgr, MouseEventKind.Press, MouseButtonCode.Middle));
        Equal("\e[<2;3;2m", Send(sgr, MouseEventKind.Release, MouseButtonCode.Right));
        Equal("\e[<64;3;2M", Send(sgr, MouseEventKind.Press, MouseButtonCode.WheelUp));
        Equal("\e[<65;3;2M", Send(sgr, MouseEventKind.Press, MouseButtonCode.WheelDown));
        Equal(null, Send(sgr, MouseEventKind.Release, MouseButtonCode.WheelUp));
        Equal("\e[<28;3;2M", Send(sgr, MouseEventKind.Press, MouseButtonCode.Left,
            modifiers: KeyModifiers.Shift | KeyModifiers.Alt | KeyModifiers.Control));
        Equal(null, Send(TerminalInputModes.Default, MouseEventKind.Press, MouseButtonCode.Left));

        Equal("\e[M #\"", Send(legacy, MouseEventKind.Press, MouseButtonCode.Left));
        Equal("\e[M##\"", Send(legacy, MouseEventKind.Release, MouseButtonCode.Right));
        Equal("\e[M`#\"", Send(legacy, MouseEventKind.Press, MouseButtonCode.WheelUp));
        // The last cell that stays one byte in UTF-8, and the first that does not.
        var edge = Send(legacy, MouseEventKind.Press, MouseButtonCode.Left, 94, 94)!;
        Equal(6, System.Text.Encoding.UTF8.GetByteCount(edge));
        Equal(127, (int)edge[^1]);
        Equal(null, Send(legacy, MouseEventKind.Press, MouseButtonCode.Left, 0, 95));
        Equal(null, Send(legacy, MouseEventKind.Press, MouseButtonCode.Left, 95, 0));
        Equal("\e[M#\u007f!", Send(legacy, MouseEventKind.Release, MouseButtonCode.Left, 0, 300));
        Equal("\e[<0;301;1M", Send(sgr, MouseEventKind.Press, MouseButtonCode.Left, 0, 300));

        Equal(null, Send(sgr, MouseEventKind.Move, MouseButtonCode.Left));
        var drag = sgr with { Mouse = TerminalMouse.Drag };
        Equal(null, Send(drag, MouseEventKind.Move, MouseButtonCode.None));
        Equal("\e[<32;3;2M", Send(drag, MouseEventKind.Move, MouseButtonCode.Left));
        var motion = sgr with { Mouse = TerminalMouse.Motion };
        Equal("\e[<35;3;2M", Send(motion, MouseEventKind.Move, MouseButtonCode.None));
        var encoder = new MouseEncoder();
        Equal("\e[<0;1;1M", encoder.Encode(motion, MouseEventKind.Press, MouseButtonCode.Left, new(0, 0), default));
        Equal(null, encoder.Encode(motion, MouseEventKind.Move, MouseButtonCode.Left, new(0, 0), default));
        Equal("\e[<32;2;1M", encoder.Encode(motion, MouseEventKind.Move, MouseButtonCode.Left, new(0, 1), default));
        Equal(null, encoder.Encode(motion, MouseEventKind.Move, MouseButtonCode.Left, new(0, 1), default));
        Equal("\e[<32;1;1M", encoder.Encode(motion, MouseEventKind.Move, MouseButtonCode.Left, new(0, 0), default));

        Equal("\e[A\e[A\e[A", MouseEncoder.WheelArrows(1, false));
        Equal("\eOB\eOB\eOB\eOB\eOB\eOB", MouseEncoder.WheelArrows(-2, true));
        Equal(null, MouseEncoder.WheelArrows(0, false));
        Console.WriteLine("PASS mouse reports: SGR, legacy limit, modes, modifiers, changed cells and wheel arrows");
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, received {actual}.");
    }
}
