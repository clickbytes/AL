namespace AL.Desktop;

/// <summary>
/// The selected cells of one terminal: single cells, words and rows by one, two and three clicks, and what a drag
/// adds to them. Rows are counted from the first history row.
/// </summary>
internal sealed class TerminalSelection(TerminalSurface surface)
{
    private SelectionUnit unit;

    internal bool CopyOnSelect { get; set; }
    internal CellSelection? Range { get; private set; }
    internal bool Exists => Range is not null;

    /// <summary>A release copies what is selected.</summary>
    internal bool CopiesOnRelease => CopyOnSelect && Range is not null;

    /// <summary>The selected text, or null without a selection.</summary>
    internal string? Text => surface.Frame is { } frame && Range is { } range ? TerminalGrid.Copy(frame, range) : null;

    /// <summary>The selected text for a command, or null when there is none or it is too large for a menu.</summary>
    internal string? Context()
    {
        if (surface.Frame is not { } frame || Range is not { } range) return null;
        // Keep palette and menu construction bounded even on Select All in a long scrollback.
        if ((long)(range.Last.Row - range.First.Row + 1) * frame.Columns > 512 * 1024) return null;
        return TerminalGrid.Copy(frame, range);
    }

    /// <summary>Starts a selection where the button went down. Needs a frame.</summary>
    internal void Press(CellPoint cell, int clicks)
    {
        var frame = surface.Frame!;
        unit = clicks switch { < 2 => SelectionUnit.Cell, 2 => SelectionUnit.Word, _ => SelectionUnit.Row };
        Range = unit switch
        {
            SelectionUnit.Word => WordSelection.Word(frame, cell),
            SelectionUnit.Row => WordSelection.Row(frame, cell),
            _ => new(cell, cell)
        };
    }

    /// <returns>True when the drag changed the selection.</returns>
    internal bool Drag(CellPoint cell)
    {
        if (Range is not { } range) return false;
        var next = unit == SelectionUnit.Cell
            ? range with { End = cell } : WordSelection.Extend(surface.Frame!, unit, range.Start, cell);
        if (next == range) return false;
        Range = next;
        return true;
    }

    /// <summary>
    /// A plain click selects nothing, and so do blank cells and rows that were clicked twice or three times: an empty
    /// selection would let Ctrl+C clear the clipboard. A word of one character stays selected.
    /// </summary>
    /// <returns>True when such a selection was dropped.</returns>
    internal bool DropEmpty()
    {
        if (Range is not { } made) return false;
        var nothing = unit == SelectionUnit.Cell ? made.Start == made.End
            : surface.Frame is not { } frame || TerminalGrid.Copy(frame, made).Length == 0;
        if (nothing) Range = null;
        return nothing;
    }

    /// <summary>Selects the screen and the loaded history.</summary>
    /// <returns>False when there is nothing to select.</returns>
    internal bool SelectAll()
    {
        if (surface.Frame is not { Rows: > 0, Columns: > 0 } current) return false;
        var rows = current.Rows + (current.Alternate ? 0 : current.History.Length);
        Range = new(new(0, 0), new(rows - 1, current.Columns - 1));
        return true;
    }

    /// <summary>Earlier rows were put in front of the history.</summary>
    internal void MoveDown(int rows)
    {
        if (Range is not { } range) return;
        Range = new(range.Start with { Row = range.Start.Row + rows }, range.End with { Row = range.End.Row + rows });
    }

    internal void Clear() => Range = null;
}
