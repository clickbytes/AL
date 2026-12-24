using Avalonia.Input;
using Avalonia.Platform.Storage;

namespace AL.Desktop;

/// <summary>Habits of other terminals: words and rows by clicks, and dropped files.</summary>
internal sealed partial class TerminalView
{
    private SelectionUnit selectionUnit;

    /// <summary>Files or folders were dropped here. The owner of the pane knows the shell and types them.</summary>
    internal event Func<IReadOnlyList<string>, Task>? FilesDropped;

    private CellSelection PressedSelection(CellPoint cell, int clicks)
    {
        selectionUnit = clicks switch { < 2 => SelectionUnit.Cell, 2 => SelectionUnit.Word, _ => SelectionUnit.Row };
        return selectionUnit switch
        {
            SelectionUnit.Word => WordSelection.Word(frame!, cell),
            SelectionUnit.Row => WordSelection.Row(frame!, cell),
            _ => new(cell, cell)
        };
    }

    private CellSelection DraggedSelection(CellSelection range, CellPoint cell) => selectionUnit == SelectionUnit.Cell
        ? range with { End = cell } : WordSelection.Extend(frame!, selectionUnit, range.Start, cell);

    // A plain click and a double click on a blank cell select nothing. A word of one character stays selected.
    private bool SelectsNothing(CellSelection range) => range.Start == range.End &&
        (selectionUnit == SelectionUnit.Cell || frame is null || TerminalGrid.Copy(frame, range).Length == 0);

    private void AcceptDrops()
    {
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.DragEffects = FilesDropped is not null && e.DataTransfer.Contains(DataFormat.File)
                ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        });
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            e.Handled = true;
            if (FilesDropped is not { } dropped || e.DataTransfer.TryGetFiles() is not { Length: > 0 } items) return;
            // First, because a pane can write only while it is the active one.
            Focus();
            _ = dropped([.. items.Select(item => item.TryGetLocalPath() ?? "")]);
        });
    }
}
