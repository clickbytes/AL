using Avalonia.Input;
using Avalonia.Platform.Storage;

namespace AL.Desktop;

/// <summary>Habits of other terminals: words and rows by clicks, the clipboard by the mouse and dropped files.</summary>
internal sealed partial class TerminalView
{
    private SelectionUnit selectionUnit;
    private bool copyOnSelect;
    private bool rightClickPaste;

    /// <summary>Files or folders were dropped here. The owner of the pane knows the shell and types them.</summary>
    internal event Func<IReadOnlyList<string>, Task>? FilesDropped;

    internal Task InsertPathsAsync(IReadOnlyList<string> paths) => FilesDropped?.Invoke(paths) ?? Task.CompletedTask;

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

    // A plain click selects nothing, and so do blank cells and rows that were clicked twice or three times: an empty
    // selection would let Ctrl+C clear the clipboard. A word of one character stays selected.
    private bool SelectsNothing(CellSelection range) => selectionUnit == SelectionUnit.Cell
        ? range.Start == range.End : frame is null || TerminalGrid.Copy(frame, range).Length == 0;

    // Shift+right click stays the way to the pane menu.
    private bool IsPasteClick(MouseButton button, KeyModifiers modifiers) =>
        rightClickPaste && frame is not null && button == MouseButton.Right && !modifiers.HasFlag(KeyModifiers.Shift);

    private void PasteByRightClick()
    {
        if (CanWrite) _ = RequestPasteAsync();
        else Feedback.Announce("Read-only");
    }

    private void CopySelected()
    {
        if (copyOnSelect && selection is not null) _ = CopySelectionAsync();
    }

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
            if (e.DataTransfer.TryGetFiles() is not { Length: > 0 } items) return;
            _ = InsertPathsAsync([.. items.Select(item => item.TryGetLocalPath() ?? "")]);
        });
    }
}
