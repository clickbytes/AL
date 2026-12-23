using AL.Session.Contracts;
using Devolutions.Terminal.Core;

namespace AL.Terminal;

/// <summary>The OSC 133 prompt rows of the main screen and its history, read once for each output offset.</summary>
internal sealed class ScreenPrompts(TerminalEngine terminal)
{
    private TerminalPrompts? prompts;

    internal TerminalPrompts Read(long offset)
    {
        if (prompts?.Offset != offset) prompts = Scan(offset);
        return prompts with { Rows = [.. prompts.Rows] };
    }

    // The engine shows the marks of history rows only in a copy of the whole buffer, so nothing asks for this often.
    private TerminalPrompts Scan(long offset)
    {
        var folder = ReportedFolder.Parse(terminal.WorkingDirectory);
        if (terminal.AlternateBufferActive) return new(offset, 0, [], folder, true);
        var buffer = terminal.Buffer.CreateSnapshot(true);
        List<int> rows = [];
        // The newest prompts are the ones that stay.
        for (int row = buffer.Lines.Count - 1; row >= 0 && rows.Count < TerminalPrompts.Limit; row--)
            if (buffer.Lines[row].Mark is not null) rows.Add(row);
        rows.Reverse();
        return new(offset, buffer.HistoryCount, [.. rows], folder, false);
    }
}
