namespace AL.Terminal;

/// <summary>
/// Whether the output so far ends between two characters or control sequences. A read can end inside one, and
/// nothing else may be fed to the engine there.
/// </summary>
internal sealed class SequenceBoundary
{
    private const byte Escape = 0x1B, Bell = 0x07, Cancel = 0x18, Substitute = 0x1A;

    private enum Part { None, Escape, Control, Command, Text, TextEscape }

    private Part part;
    private bool bellEnds;
    // Continuation bytes that a UTF-8 character still needs.
    private int missing;

    internal bool Reached => part == Part.None && missing == 0;

    internal void Follow(ReadOnlySpan<byte> bytes)
    {
        foreach (var value in bytes) Follow(value);
    }

    private void Follow(byte value)
    {
        if (value is Cancel or Substitute)
        {
            part = Part.None;
            missing = 0;
            return;
        }
        switch (part)
        {
            case Part.None when value == Escape:
                missing = 0;
                part = Part.Escape;
                break;
            case Part.None:
                missing = value switch
                {
                    < 0x80 => 0,
                    < 0xC0 => Math.Max(0, missing - 1),
                    < 0xE0 => 1,
                    < 0xF0 => 2,
                    _ => 3
                };
                break;
            case Part.Text:
                if (value == Escape) part = Part.TextEscape;
                else if (value == Bell && bellEnds) part = Part.None;
                break;
            case Part.TextEscape when value == (byte)'\\':
                part = Part.None;
                break;
            case var _ when value == Escape:
                part = Part.Escape;
                break;
            case Part.Control:
                if (value is >= 0x40 and <= 0x7E) part = Part.None;
                break;
            case Part.Command:
                if (value is >= 0x30 and <= 0x7E) part = Part.None;
                break;
            default:
                Begin(value);
                break;
        }
    }

    // The byte after an escape. It also ends a text that was not closed.
    private void Begin(byte value)
    {
        bellEnds = value == (byte)']';
        part = value switch
        {
            (byte)'[' => Part.Control,
            (byte)']' or (byte)'P' or (byte)'X' or (byte)'^' or (byte)'_' => Part.Text,
            >= 0x20 and <= 0x2F => Part.Command,
            >= 0x30 and <= 0x7E => Part.None,
            _ => Part.Escape
        };
    }
}
