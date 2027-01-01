using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using SkiaSharp;

/// <summary>A run that is drawn as one block looks the same as its cells drawn one by one.</summary>
internal static class TerminalPaintChecks
{
    // A character of its own width for each cell makes the painter draw cell by cell.
    private static TerminalRun CellByCell(TerminalRun run) =>
        run with { CellWidths = Enumerable.Repeat(1, run.Text.Length).ToArray() };

    internal static void Run()
    {
        using var held = new Held(TerminalFonts.Create("Consolas") ??
            throw new InvalidOperationException("Consolas is not installed."));
        var fonts = held.Fonts;
        // The last one has characters that Consolas lacks.
        foreach (var line in new[] { "   File  1234  item-0799.txt     ", "┌──┐ zażółć │ └──┘ ∑ Жук", "⏺ done ✻ 12 ⎿ next" })
        foreach (var size in new[] { 12, 14, 16, 18, 20 })
        foreach (var style in new[] { 0, 1, 4, 5, 8 })
        foreach (var selection in new CellSelection?[] { null, new(new(0, 5), new(0, 11)), new(new(0, 0), new(3, 2)) })
        {
            var run = new TerminalRun(0, 2, line, 0xD4EEFF, 0x212B30, style);
            if (!Draw(run, size, selection, fonts).SequenceEqual(Draw(CellByCell(run), size, selection, fonts)))
                throw new InvalidOperationException(
                    $"The block changed pixels of \"{line}\" at size {size}, style {style}, selection {selection}.");
        }
        var plain = new TerminalRun(0, 2, "selected text", 0xD4EEFF, 0x212B30);
        if (Draw(plain, 14, new(new(0, 5), new(0, 11)), fonts).SequenceEqual(Draw(plain, 14, null, fonts)))
            throw new InvalidOperationException("A selection does not show.");
        Console.WriteLine("PASS blocks of glyphs against single cells: ASCII, other scripts and lacking characters, " +
            "five sizes, bold, underline, inverse and three selections");
    }

    private static SKColor[] Draw(TerminalRun run, int size, CellSelection? selection, TerminalFonts fonts)
    {
        using var bitmap = new SKBitmap(600, 60);
        using var canvas = new SKCanvas(bitmap);
        var frame = new TerminalFrame(1, 40, 1, 0, 0, false, false, false, [run], []);
        TerminalPainter.Paint(canvas, new Rect(0, 0, bitmap.Width, bitmap.Height), frame, 0,
            selection, false, CursorShape.Bar, TerminalTheme.Carbon, new TerminalMetrics(size), fonts);
        return bitmap.Pixels;
    }

    private sealed class Held(TerminalFonts fonts) : IDisposable
    {
        internal TerminalFonts Fonts => fonts;
        public void Dispose() => fonts.Release();
    }
}
