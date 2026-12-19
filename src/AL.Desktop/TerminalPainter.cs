using System.Text;
using AL.Session.Contracts;
using Avalonia;
using SkiaSharp;

namespace AL.Desktop;

internal static class TerminalPainter
{
    private static readonly SKColor Background = SKColor.Parse("#15191F");
    private static readonly SKColor Foreground = SKColor.Parse("#CDD8E3");
    private static readonly SKColor Selection = SKColor.Parse("#334D67");
    private static readonly SKColor Accent = SKColor.Parse("#91DEC5");
    private static readonly SKTypeface Regular = SKTypeface.FromFamilyName("Consolas");
    private static readonly SKTypeface Bold = SKTypeface.FromFamilyName("Consolas", SKFontStyle.Bold);

    public static void Paint(SKCanvas canvas, Rect bounds, TerminalFrame? frame,
        int historyOffset, CellSelection? selection, bool focused)
    {
        canvas.Save();
        try
        {
            canvas.ClipRect(new SKRect(0, 0, (float)bounds.Width, (float)bounds.Height));
            using var brush = new SKPaint { Color = Background };
            canvas.DrawRect(0, 0, (float)bounds.Width, (float)bounds.Height, brush);
            using var text = new SKPaint { Color = Foreground, Typeface = Regular, TextSize = 15, IsAntialias = true };
            if (frame is null)
            {
                canvas.DrawText("Open PowerShell or Command Prompt to start.", 16, 36, text);
                return;
            }

            var history = frame.Alternate ? [] : frame.History;
            var start = history.Length - historyOffset;
            var end = start + frame.Rows;
            if (selection is { } range)
            {
                brush.Color = Selection;
                for (var row = Math.Max(start, range.First.Row); row < Math.Min(end, range.Last.Row + 1); row++)
                {
                    var left = row == range.First.Row ? range.First.Column : 0;
                    var right = row == range.Last.Row ? range.Last.Column + 1 : frame.Columns;
                    canvas.DrawRect(X(left), Y(row - start), X(right) - X(left), (float)TerminalGrid.CellHeight, brush);
                }
            }
            for (var row = start; row < Math.Min(end, history.Length); row++)
                Run(new TerminalRun(row, 0, history[row], 0xCDD8E3, 0x15191F), row, start);
            foreach (var run in frame.Runs)
            {
                var row = run.Row + history.Length;
                if (row >= start && row < end)
                    Run(run, row, start);
            }
            if (frame.CursorVisible && historyOffset == 0)
            {
                brush.Color = Accent;
                var x = X(frame.CursorColumn);
                var y = Y(frame.CursorRow);
                canvas.DrawRect(x, y + 1, focused ? 2 : 1, (float)TerminalGrid.CellHeight - 3, brush);
            }

            void Run(TerminalRun run, int absoluteRow, int firstRow)
            {
                var inverse = (run.Style & 8) != 0;
                var foreground = Color(inverse ? run.Background : run.Foreground);
                var background = Color(inverse ? run.Foreground : run.Background);
                text.Color = foreground;
                var typeface = (run.Style & 1) != 0 ? Bold : Regular;
                text.Typeface = typeface;
                text.TextSkewX = (run.Style & 2) != 0 ? -0.22f : 0;
                var y = Y(absoluteRow - firstRow);
                foreach (var cell in TerminalGrid.Cells(run.Text, run.Column, run.CellWidths))
                {
                    if (cell.Column >= frame.Columns)
                        break;
                    var x = X(cell.Column);
                    var width = (float)(TerminalGrid.CellWidth * cell.Width);
                    var selected = selection?.Contains(new CellPoint(absoluteRow, cell.Column)) == true ||
                        (cell.Width == 2 && selection?.Contains(new CellPoint(absoluteRow, cell.Column + 1)) == true);
                    brush.Color = selected ? Selection : background;
                    canvas.DrawRect(x, y, width, (float)TerminalGrid.CellHeight, brush);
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
                        canvas.DrawText(glyph, x, y + 14, text);
                        text.Typeface = typeface;
                    }
                    if ((run.Style & 4) != 0)
                    {
                        brush.Color = foreground;
                        canvas.DrawRect(x, y + 16, width, 1, brush);
                    }
                }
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
