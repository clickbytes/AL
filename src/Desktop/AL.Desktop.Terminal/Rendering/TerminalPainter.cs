using AL.Session.Contracts;
using Avalonia;
using SkiaSharp;

namespace AL.Desktop;

/// <summary>Draws one frame of a terminal: the background, the selection, the rows that are in view and the cursor.</summary>
internal static class TerminalPainter
{
    internal static void Paint(SKCanvas canvas, Rect bounds, TerminalFrame? frame, int historyOffset,
        CellSelection? selection, bool focused, CursorShape? cursor, TerminalTheme theme, TerminalMetrics metrics,
        TerminalFonts fonts)
    {
        var area = new SKRect(0, 0, (float)bounds.Width, (float)bounds.Height);
        canvas.Save();
        try
        {
            canvas.ClipRect(area);
            using (var background = new SKPaint { Color = SKColor.Parse(theme.Background) }) canvas.DrawRect(area, background);
            // Home and the saved-pane header own empty states. An attached
            // observer can briefly have no frame while waiting for the first draw.
            if (frame is null) return;
            PaintRows(canvas, frame, historyOffset, selection, theme, metrics, fonts);
            if (frame.CursorVisible && historyOffset == 0 && cursor is { } shape)
                PaintCursor(canvas, new(metrics.X(frame.CursorColumn), metrics.Y(frame.CursorRow)), shape, focused, theme, metrics);
        }
        finally
        {
            canvas.Restore();
        }
    }

    // Rows are counted from the first history row.
    private static void PaintRows(SKCanvas canvas, TerminalFrame frame, int historyOffset, CellSelection? selection,
        TerminalTheme theme, TerminalMetrics metrics, TerminalFonts fonts)
    {
        using var painter = new TerminalRunPainter(canvas, fonts, metrics, theme, frame.Columns, selection);
        var history = frame.Alternate ? [] : frame.History;
        var start = history.Length - historyOffset;
        var end = start + frame.Rows;
        if (selection is { } range)
            for (var row = Math.Max(start, range.First.Row); row < Math.Min(end, range.Last.Row + 1); row++)
                painter.DrawSelection(row, metrics.Y(row - start));
        for (var row = start; row < Math.Min(end, history.Length); row++)
            painter.Draw(history[row], row, metrics.Y(row - start));
        foreach (var run in frame.Runs)
        {
            var row = run.Row + history.Length;
            if (row >= start && row < end) painter.Draw(run, row, metrics.Y(row - start));
        }
    }

    private static void PaintCursor(SKCanvas canvas, SKPoint cell, CursorShape shape, bool focused, TerminalTheme theme,
        TerminalMetrics metrics)
    {
        using var brush = new SKPaint { Color = SKColor.Parse(theme.Accent) };
        var width = (float)metrics.CellWidth;
        var height = (float)metrics.CellHeight - 3;
        var line = focused ? 2 : 1;
        switch (shape)
        {
            case CursorShape.Block:
                // Seen through, so that the character stays readable. Without focus only its outline.
                brush.Color = brush.Color.WithAlpha(0x90);
                if (!focused)
                {
                    brush.Style = SKPaintStyle.Stroke;
                    brush.StrokeWidth = 1;
                }
                canvas.DrawRect(cell.X, cell.Y + 1, width, height, brush);
                break;
            case CursorShape.Underline:
                canvas.DrawRect(cell.X, cell.Y + 1 + height - line, width, line, brush);
                break;
            default:
                canvas.DrawRect(cell.X, cell.Y + 1, line, height, brush);
                break;
        }
    }

    internal static float X(int column) => (float)(TerminalGrid.Inset + column * TerminalGrid.CellWidth);
    internal static float Y(int row) => (float)(TerminalGrid.Inset + row * TerminalGrid.CellHeight);
}
