using System.Text;
using AL.Session.Contracts;
using Avalonia.Input;

namespace AL.Desktop;

/// <summary>The button codes of the xterm mouse protocol. None is a movement without a held button.</summary>
internal enum MouseButtonCode { Left = 0, Middle = 1, Right = 2, None = 3, WheelUp = 64, WheelDown = 65 }

internal enum MouseEventKind { Press, Release, Move }

/// <summary>
/// The reports of the mouse for a program (xterm control sequences, "Mouse Tracking"). It remembers the last
/// reported cell, so that a movement inside one cell is not repeated.
/// </summary>
internal sealed class MouseEncoder
{
    // The host encodes the input as UTF-8, which keeps a legacy byte only up to 127. The protocol itself would
    // reach 223, but a larger value would arrive as two bytes and name another cell.
    internal const int LegacyLimit = 127 - 32;
    private CellPoint? last;

    /// <param name="cell">A cell of the visible screen, counted from 0.</param>
    internal string? Encode(TerminalInputModes modes, MouseEventKind kind, MouseButtonCode button, CellPoint cell,
        KeyModifiers modifiers)
    {
        var wheel = button is MouseButtonCode.WheelUp or MouseButtonCode.WheelDown;
        var reported = modes.Mouse != TerminalMouse.None && kind switch
        {
            MouseEventKind.Press => button != MouseButtonCode.None,
            MouseEventKind.Release => button != MouseButtonCode.None && !wheel,
            _ => !wheel && cell != last && (modes.Mouse == TerminalMouse.Motion ||
                modes.Mouse == TerminalMouse.Drag && button != MouseButtonCode.None)
        };
        if (!reported) return null;

        int column = Math.Max(0, cell.Column) + 1, row = Math.Max(0, cell.Row) + 1;
        if (!modes.SgrMouse && (column > LegacyLimit || row > LegacyLimit))
        {
            // A release must arrive after its press, so it moves to the last cell that can be named.
            if (kind != MouseEventKind.Release) return null;
            column = Math.Min(column, LegacyLimit);
            row = Math.Min(row, LegacyLimit);
        }
        last = cell;

        var code = (int)button + (kind == MouseEventKind.Move ? 32 : 0) +
            (modifiers.HasFlag(KeyModifiers.Shift) ? 4 : 0) +
            (modifiers.HasFlag(KeyModifiers.Alt) ? 8 : 0) +
            (modifiers.HasFlag(KeyModifiers.Control) ? 16 : 0);
        if (modes.SgrMouse)
            return $"\e[<{code};{column};{row}{(kind == MouseEventKind.Release ? 'm' : 'M')}";
        // The legacy form does not say which button was released.
        if (kind == MouseEventKind.Release) code = code - (int)button + (int)MouseButtonCode.None;
        return $"\e[M{(char)(code + 32)}{(char)(column + 32)}{(char)(row + 32)}";
    }

    /// <summary>The wheel in an alternate screen without mouse reporting: three arrow keys for each step.</summary>
    internal static string? WheelArrows(int steps, bool applicationCursor)
    {
        if (steps == 0) return null;
        var arrow = (applicationCursor ? "\eO" : "\e[") + (steps > 0 ? "A" : "B");
        return new StringBuilder().Insert(0, arrow, Math.Min(Math.Abs(steps), 100) * 3).ToString();
    }
}
