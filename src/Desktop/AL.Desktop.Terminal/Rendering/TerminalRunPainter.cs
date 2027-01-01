using System.Buffers;
using System.Text;
using AL.Session.Contracts;
using SkiaSharp;

namespace AL.Desktop;

/// <summary>
/// Draws the runs of one frame. A run whose characters take one cell each is drawn as one block of glyphs on the cell
/// grid, selected or not. Only the others, such as wide and combined characters, are drawn cell by cell.
/// </summary>
internal sealed class TerminalRunPainter : IDisposable
{
    private const float Slant = -0.22f;
    private const int OnStack = 240;
    private static readonly SearchValues<char> OneCell = SearchValues.Create(OneCellCharacters());

    private readonly SKCanvas canvas;
    private readonly TerminalFonts fonts;
    private readonly TerminalMetrics metrics;
    private readonly int columns;
    private readonly CellSelection? selection;
    private readonly SKColor themeText, themeBackground, themeSelection;
    private readonly SKPaint fill = new();
    private readonly SKPaint text;
    private readonly SKTextBlobBuilder glyphRuns = new();
    private readonly SKFont?[] faces = new SKFont?[4];

    internal TerminalRunPainter(SKCanvas canvas, TerminalFonts fonts, TerminalMetrics metrics, TerminalTheme theme,
        int columns, CellSelection? selection)
    {
        (this.canvas, this.fonts, this.metrics, this.columns, this.selection) =
            (canvas, fonts, metrics, columns, selection);
        themeText = SKColor.Parse(theme.Text);
        themeBackground = SKColor.Parse(theme.Background);
        themeSelection = SKColor.Parse(theme.Selected);
        text = new() { TextSize = metrics.FontSize, IsAntialias = true };
    }

    /// <summary>Fills the selected cells of a row, also where no run draws.</summary>
    internal void DrawSelection(int row, float y)
    {
        var (from, to) = Selected(row);
        Fill(from, to, y, themeSelection);
    }

    internal void Draw(TerminalRun run, int row, float y)
    {
        var inverse = (run.Style & 8) != 0;
        var foreground = Resolve(run.Foreground, run.ForegroundDefault);
        var background = Resolve(run.Background, run.BackgroundDefault);
        if (inverse) (foreground, background) = (background, foreground);
        Draw(run.Text, run.Column, run.CellWidths, run.Style, foreground, background, row, y);
    }

    /// <summary>A row of the history, which has no colours.</summary>
    internal void Draw(string line, int row, float y) =>
        Draw(line, 0, null, 0, themeText, themeBackground, row, y);

    private void Draw(string content, int column, int[]? widths, int style, SKColor foreground, SKColor background,
        int row, float y)
    {
        text.Color = foreground;
        var end = widths is null && !content.AsSpan().ContainsAnyExcept(OneCell)
            ? DrawBlock(content, column, style, background, row, y)
            : DrawCells(content, column, widths, style, background, row, y);
        if ((style & 4) == 0 || end <= column) return;
        fill.Color = foreground;
        canvas.DrawRect(metrics.X(column), y + metrics.Underline, metrics.X(end) - metrics.X(column), 1, fill);
    }

    private int DrawBlock(string content, int column, int style, SKColor background, int row, float y)
    {
        var end = Math.Min(column + content.Length, columns);
        if (end <= column) return column;
        Fill(column, end, y, background);
        var (from, to) = Selected(row);
        Fill(Math.Max(from, column), Math.Min(to, end), y, themeSelection);

        var visible = content.AsSpan(0, end - column).TrimEnd(' ');
        if (visible.IsEmpty) return end;
        var font = Font(style);
        Span<ushort> glyphs = visible.Length <= OnStack ? stackalloc ushort[visible.Length] : new ushort[visible.Length];
        Span<float> places = visible.Length <= OnStack ? stackalloc float[visible.Length] : new float[visible.Length];
        font.GetGlyphs(visible, glyphs);
        var count = 0;
        for (var i = 0; i < visible.Length; i++)
        {
            if (visible[i] == ' ') continue;
            var place = metrics.X(column + i);
            // The family lacks this one.
            if (glyphs[i] == 0) DrawCell(visible.Slice(i, 1).ToString(), style, column + i, 1, y);
            else (glyphs[count], places[count++]) = (glyphs[i], place);
        }
        if (count == 0) return end;
        glyphRuns.AddHorizontalRun(glyphs[..count], font, places[..count], 0);
        using var block = glyphRuns.Build();
        canvas.DrawText(block, 0, y + metrics.Baseline, text);
        return end;
    }

    private int DrawCells(string content, int column, int[]? widths, int style, SKColor background, int row, float y)
    {
        var (from, to) = Selected(row);
        var end = column;
        foreach (var cell in TerminalGrid.Cells(content, column, widths))
        {
            if (cell.Column >= columns) break;
            end = cell.Column + cell.Width;
            // Both halves of a wide character look selected when one of them is.
            Fill(cell.Column, end, y, cell.Column < to && end > from ? themeSelection : background);
            if (cell.Text != " ") DrawCell(cell.Text, style, cell.Column, cell.Width, y);
        }
        return end;
    }

    private void DrawCell(string character, int style, int column, int width, float y)
    {
        // SKPaint.DrawText does not position combining marks. Prefer a composed glyph
        // when Unicode defines one. Keep the VT state and clipboard bytes unchanged.
        var glyph = character.Length > 1 ? character.Normalize(NormalizationForm.FormC) : character;
        var face = (style & 1) != 0 ? fonts.Bold : fonts.Regular;
        var other = fonts.Other(face, Rune.GetRuneAt(glyph, 0).Value);
        text.Typeface = other ?? face;
        text.TextSkewX = (style & 2) != 0 ? Slant : 0;
        var x = metrics.X(column);
        if (other is null)
        {
            canvas.DrawText(glyph, x, y + metrics.Baseline, text);
            return;
        }
        // A character of another family can be wider than its cells and must not run into the next one.
        canvas.Save();
        canvas.ClipRect(new SKRect(x, y, metrics.X(column + width), y + (float)metrics.CellHeight));
        canvas.DrawText(glyph, x, y + metrics.Baseline, text);
        canvas.Restore();
    }

    private void Fill(int from, int to, float y, SKColor color)
    {
        if (to <= from) return;
        fill.Color = color;
        canvas.DrawRect(metrics.X(from), y, metrics.X(to) - metrics.X(from), (float)metrics.CellHeight, fill);
    }

    // The selected columns of a row, without the last one. Nothing is selected where the two are equal.
    private (int From, int To) Selected(int row)
    {
        if (selection is not { } range || row < range.First.Row || row > range.Last.Row) return (0, 0);
        return (row == range.First.Row ? range.First.Column : 0, row == range.Last.Row ? range.Last.Column + 1 : columns);
    }

    // Bold and slanted are the two lowest bits of a style.
    private SKFont Font(int style)
    {
        var index = style & 3;
        return faces[index] ??= new SKFont((index & 1) != 0 ? fonts.Bold : fonts.Regular, metrics.FontSize)
        {
            SkewX = (index & 2) != 0 ? Slant : 0,
            Edging = SKFontEdging.Antialias
        };
    }

    private SKColor Resolve(int rgb, TerminalDefaultColor role) => role switch
    {
        TerminalDefaultColor.Foreground => themeText,
        TerminalDefaultColor.Background => themeBackground,
        _ => new((uint)rgb | 0xFF000000)
    };

    // Latin, Greek, Cyrillic, punctuation, arrows, mathematics, box drawing, blocks, symbols and braille: none of them
    // joins another character, and the host marks the wide ones with a width.
    private static string OneCellCharacters()
    {
        var characters = new StringBuilder();
        foreach (var (first, last) in new[]
        {
            (' ', '~'), ('\u00A0', '\u00AC'), ('\u00AE', '\u02FF'), ('\u0370', '\u0482'), ('\u048A', '\u052F'),
            ('\u2010', '\u2027'), ('\u2030', '\u205E'), ('\u2070', '\u20CF'), ('\u2100', '\u2BFF')
        })
            for (var character = first; character <= last; character++) characters.Append(character);
        return characters.ToString();
    }

    public void Dispose()
    {
        foreach (var face in faces) face?.Dispose();
        glyphRuns.Dispose();
        text.Dispose();
        fill.Dispose();
    }
}
