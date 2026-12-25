using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using SkiaSharp;

internal static class TerminalPaintChecks
{
    internal static void Run()
    {
        const string line = "   File  1234  item-0799.txt     ";
        foreach (var size in new[] { 12, 14, 16, 18, 20 })
        foreach (var style in new[] { 0, 1, 4, 5, 8 })
        {
            var run = new TerminalRun(0, 2, line, 0xD4EEFF, 0x212B30, style);
            var expected = Draw(run with { CellWidths = Enumerable.Repeat(1, line.Length).ToArray() }, size);
            var actual = Draw(run, size);
            if (!actual.SequenceEqual(expected))
                throw new InvalidOperationException($"ASCII batch changed cell pixels at size {size}, style {style}.");
        }
        Console.WriteLine("PASS ASCII batch vs explicit cells at five font sizes, bold, underline and inverse");
    }

    private static SKColor[] Draw(TerminalRun run, int size)
    {
        using var bitmap = new SKBitmap(600, 60);
        using var canvas = new SKCanvas(bitmap);
        using var regular = SKTypeface.FromFamilyName("Consolas");
        using var bold = SKTypeface.FromFamilyName("Consolas", SKFontStyle.Bold);
        var frame = new TerminalFrame(1, 40, 1, 0, 0, false, false, false, [run], []);
        TerminalPainter.Paint(canvas, new Rect(0, 0, bitmap.Width, bitmap.Height), frame, 0,
            null, false, CursorShape.Bar, TerminalTheme.Carbon, new TerminalMetrics(size), regular, bold);
        return bitmap.Pixels;
    }
}
