using System.Text;
using AL.Session.Contracts;
using Avalonia;
using SkiaSharp;

namespace AL.Desktop;

internal static class TerminalPainter
{
    internal static bool IsMonospaced(SKTypeface face)
    {
        using var font = new SKFont(face, 16);
        var narrow = font.GetGlyph('i');
        var wide = font.GetGlyph('W');
        return narrow != 0 && wide != 0 && Math.Abs(font.MeasureText([narrow]) -
            font.MeasureText([wide])) < 0.1f;
    }

    public static void Paint(SKCanvas canvas, Rect bounds, TerminalFrame? frame,
        int historyOffset, CellSelection? selection, bool focused, CursorShape? cursor, TerminalTheme theme, TerminalMetrics metrics,
        SKTypeface regularTypeface, SKTypeface boldTypeface)
    {
        var themeBackground = SKColor.Parse(theme.Background);
        var themeText = SKColor.Parse(theme.Text);
        var themeSelection = SKColor.Parse(theme.Selected);
        canvas.Save();
        try
        {
            canvas.ClipRect(new SKRect(0, 0, (float)bounds.Width, (float)bounds.Height));
            using var brush = new SKPaint { Color = themeBackground };
            canvas.DrawRect(0, 0, (float)bounds.Width, (float)bounds.Height, brush);
            using var text = new SKPaint { Color = themeText, Typeface = regularTypeface, TextSize = metrics.FontSize, IsAntialias = true };
            // Home and the saved-pane header own empty states. An attached
            // observer can briefly have no frame while waiting for the first draw.
            if (frame is null) return;

            // The common case is a fixed-width ASCII run. Position each glyph on the
            // existing cell grid, avoiding shaping advances and per-cell draw calls.
            using var regular = text.ToFont();
            text.Typeface = boldTypeface;
            using var bold = text.ToFont();
            var history = frame.Alternate ? [] : frame.History;
            var start = history.Length - historyOffset;
            var end = start + frame.Rows;
            if (selection is { } range)
            {
                brush.Color = themeSelection;
                for (var row = Math.Max(start, range.First.Row); row < Math.Min(end, range.Last.Row + 1); row++)
                {
                    var left = row == range.First.Row ? range.First.Column : 0;
                    var right = row == range.Last.Row ? range.Last.Column + 1 : frame.Columns;
                    canvas.DrawRect(metrics.X(left), metrics.Y(row - start), metrics.X(right) - metrics.X(left), (float)metrics.CellHeight, brush);
                }
            }
            for (var row = start; row < Math.Min(end, history.Length); row++)
                Run(new TerminalRun(row, 0, history[row], 0, 0), row, start, historyRow: true);
            foreach (var run in frame.Runs)
            {
                var row = run.Row + history.Length;
                if (row >= start && row < end)
                    Run(run, row, start);
            }
            if (frame.CursorVisible && historyOffset == 0 && cursor is { } shape)
            {
                brush.Color = SKColor.Parse(theme.Accent);
                var x = metrics.X(frame.CursorColumn);
                var y = metrics.Y(frame.CursorRow);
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
                        canvas.DrawRect(x, y + 1, width, height, brush);
                        brush.Style = SKPaintStyle.Fill;
                        break;
                    case CursorShape.Underline:
                        canvas.DrawRect(x, y + 1 + height - line, width, line, brush);
                        break;
                    default:
                        canvas.DrawRect(x, y + 1, line, height, brush);
                        break;
                }
            }

            void Run(TerminalRun run, int absoluteRow, int firstRow, bool historyRow = false)
            {
                var inverse = (run.Style & 8) != 0;
                var foreground = historyRow ? themeText : inverse
                    ? ResolveColor(run.Background, run.BackgroundDefault)
                    : ResolveColor(run.Foreground, run.ForegroundDefault);
                var background = historyRow ? themeBackground : inverse
                    ? ResolveColor(run.Foreground, run.ForegroundDefault)
                    : ResolveColor(run.Background, run.BackgroundDefault);
                text.Color = foreground;
                var typeface = (run.Style & 1) != 0 ? boldTypeface : regularTypeface;
                text.Typeface = typeface;
                text.TextSkewX = (run.Style & 2) != 0 ? -0.22f : 0;
                var y = metrics.Y(absoluteRow - firstRow);
                if (selection is null && run.CellWidths is null && (run.Style & 2) == 0 &&
                    run.Column >= 0 && run.Column < frame.Columns && run.Text.Length > 1 &&
                    !run.Text.AsSpan().ContainsAnyExceptInRange(' ', '~'))
                {
                    var length = Math.Min(run.Text.Length, frame.Columns - run.Column);
                    var x = metrics.X(run.Column);
                    var width = metrics.X(run.Column + length) - x;
                    brush.Color = background;
                    canvas.DrawRect(x, y, width, (float)metrics.CellHeight, brush);
                    var visible = run.Text.AsSpan(0, length).TrimEnd(' ');
                    if (!visible.IsEmpty)
                    {
                        Span<float> positions = visible.Length <= 240 ? stackalloc float[visible.Length] : new float[visible.Length];
                        for (var i = 0; i < positions.Length; i++) positions[i] = metrics.X(run.Column + i);
                        using var blob = SKTextBlob.CreateHorizontal(visible, (run.Style & 1) != 0 ? bold : regular, positions, 0);
                        canvas.DrawText(blob, 0, y + metrics.Baseline, text);
                    }
                    if ((run.Style & 4) != 0)
                    {
                        brush.Color = foreground;
                        canvas.DrawRect(x, y + metrics.Underline, width, 1, brush);
                    }
                    return;
                }
                foreach (var cell in TerminalGrid.Cells(run.Text, run.Column, run.CellWidths))
                {
                    if (cell.Column >= frame.Columns)
                        break;
                    var x = metrics.X(cell.Column);
                    var width = (float)(metrics.CellWidth * cell.Width);
                    var selected = selection?.Contains(new CellPoint(absoluteRow, cell.Column)) == true ||
                        (cell.Width == 2 && selection?.Contains(new CellPoint(absoluteRow, cell.Column + 1)) == true);
                    brush.Color = selected ? themeSelection : background;
                    canvas.DrawRect(x, y, width, (float)metrics.CellHeight, brush);
                    if (cell.Text != " ")
                    {
                        // SKPaint.DrawText does not position combining marks. Prefer a composed glyph
                        // when Unicode defines one. Keep the VT state and clipboard bytes unchanged.
                        var glyph = cell.Text.Length > 1 ? cell.Text.Normalize(NormalizationForm.FormC) : cell.Text;
                        var rune = Rune.GetRuneAt(glyph, 0).Value;
                        using var fallback = rune > 127 && typeface.GetGlyph(rune) == 0
                            ? SKFontManager.Default.MatchCharacter(rune)
                            : null;
                        if (fallback is not null)
                            text.Typeface = fallback;
                        canvas.DrawText(glyph, x, y + metrics.Baseline, text);
                        text.Typeface = typeface;
                    }
                    if ((run.Style & 4) != 0)
                    {
                        brush.Color = foreground;
                        canvas.DrawRect(x, y + metrics.Underline, width, 1, brush);
                    }
                }
            }

            SKColor ResolveColor(int rgb, TerminalDefaultColor role)
            {
                return role switch
                {
                    TerminalDefaultColor.Foreground => themeText,
                    TerminalDefaultColor.Background => themeBackground,
                    _ => Color(rgb),
                };
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private static SKColor Color(int rgb) => new((uint)rgb | 0xFF000000);
    internal static float X(int column) => (float)(TerminalGrid.Inset + column * TerminalGrid.CellWidth);
    internal static float Y(int row) => (float)(TerminalGrid.Inset + row * TerminalGrid.CellHeight);
}
