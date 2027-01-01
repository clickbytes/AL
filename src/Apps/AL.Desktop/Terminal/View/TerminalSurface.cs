using System.Globalization;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace AL.Desktop;

/// <summary>
/// What a terminal shows and how it is drawn: the frame, the cell metrics, the fonts and the theme. It takes no input.
/// </summary>
internal sealed class TerminalSurface(Action changed)
{
    private TerminalMetrics metrics = TerminalMetrics.Default;
    private FontFaces? fonts;
    private string familyName = "Consolas";

    internal TerminalFrame? Frame { get; set; }
    internal TerminalTheme Theme { get; set; } = TerminalTheme.Carbon;
    /// <summary>The search result that gets an outline.</summary>
    internal CellSelection? SearchMatch { get; set; }
    internal string Family => familyName;
    /// <summary>The font faces in use. A detached view holds none.</summary>
    internal object? Faces => fonts;

    internal int FontSize
    {
        get => metrics.FontSize;
        set
        {
            if (value == metrics.FontSize) return;
            metrics = metrics with { FontSize = value };
            changed();
        }
    }

    internal bool SetFontFamily(string? family)
    {
        var requested = string.IsNullOrWhiteSpace(family) ? "Consolas" : family.Trim();
        if (fonts is not null && string.Equals(requested, familyName, StringComparison.OrdinalIgnoreCase)) return true;
        var next = FontFaces.Create(requested);
        if (next is null) return false;
        var previous = fonts;
        fonts = next;
        familyName = next.Family;
        metrics = MeasureCells(next, metrics.FontSize);
        previous?.Release();
        changed();
        return true;
    }

    internal void LoadFonts()
    {
        if (fonts is null && !SetFontFamily(familyName) &&
            DesktopFontCatalog.Installed.TerminalFamilies.FirstOrDefault() is { } fallback)
            SetFontFamily(fallback);
    }

    internal void ReleaseFonts()
    {
        fonts?.Release();
        fonts = null;
    }

    internal (int Columns, int Rows) GridSize(Size size) =>
        (Math.Clamp((int)((size.Width - 2 * TerminalGrid.Inset) / metrics.CellWidth), 2, 240),
         Math.Clamp((int)((size.Height - 2 * TerminalGrid.Inset) / metrics.CellHeight), 2, 100));

    internal Rect CellBounds(int row, int column) =>
        new(metrics.X(column), metrics.Y(row), metrics.CellWidth, metrics.CellHeight);

    internal bool OnGrid(Point position) => Frame is not null &&
        !(position.X < TerminalGrid.Inset || position.Y < TerminalGrid.Inset ||
          position.X >= metrics.X(Frame.Columns) || position.Y >= metrics.Y(Frame.Rows));

    /// <summary>The cell of the screen under a position, or the nearest one. Needs a frame.</summary>
    internal CellPoint ScreenCell(Point position) => new(
        Math.Clamp((int)((position.Y - TerminalGrid.Inset) / metrics.CellHeight), 0, Frame!.Rows - 1),
        Math.Clamp((int)((position.X - TerminalGrid.Inset) / metrics.CellWidth), 0, Frame.Columns - 1));

    /// <summary>The same cell with its row counted from the first history row. Needs a frame.</summary>
    internal CellPoint Cell(Point position, int historyOffset)
    {
        var history = Frame!.Alternate ? 0 : Frame.History.Length;
        var cell = ScreenCell(position);
        return cell with { Row = history - historyOffset + cell.Row };
    }

    internal void Render(DrawingContext context, Size size, int historyOffset, CellSelection? selection, bool focused,
        CursorShape? cursor, Action<TerminalFrame>? drawn, LinkHover? hover)
    {
        if (fonts is null) return;
        context.Custom(new Draw(new Rect(size), Frame, historyOffset, selection, focused, cursor,
            Theme, metrics, drawn, fonts));
        if (hover is not null) DrawLink(context, size, historyOffset, hover);
        if (Frame is null || SearchMatch is not { } match)
            return;

        var topRow = Frame.Alternate ? 0 : Frame.History.Length - historyOffset;
        var row = match.First.Row - topRow;
        if (row < 0 || row >= Frame.Rows)
            return;
        var first = match.First.Column;
        var width = (match.Last.Column - first + 1) * metrics.CellWidth;
        var outline = new Rect(metrics.X(first), metrics.Y(row), width, metrics.CellHeight);
        context.DrawRectangle(null, new Pen(Brush.Parse(Theme.Accent), 2), outline);
    }

    // The underline and the address are drawn by the view, so that the address is read before it is opened.
    private void DrawLink(DrawingContext context, Size size, int historyOffset, LinkHover shown)
    {
        if (Frame is not { } frame) return;
        var top = (frame.Alternate ? 0 : frame.History.Length) - historyOffset;
        var cells = shown.Cells;
        var line = new Pen(Brush.Parse(Theme.Accent), 1);
        for (var row = Math.Max(cells.Start.Row, top); row <= Math.Min(cells.End.Row, top + frame.Rows - 1); row++)
        {
            var from = row == cells.Start.Row ? cells.Start.Column : 0;
            var to = row == cells.End.Row ? cells.End.Column + 1 : frame.Columns;
            var y = metrics.Y(row - top) + metrics.CellHeight - 1.5;
            context.DrawLine(line, new Point(metrics.X(from), y), new Point(metrics.X(to), y));
        }

        var text = new FormattedText(shown.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(familyName), 12, Brush.Parse(Theme.Text))
        {
            MaxTextWidth = Math.Max(1, size.Width - 16)
        };
        // At the bottom, unless that would cover the link itself.
        var height = text.Height + 8;
        var box = Math.Max(0, size.Height - height);
        if (metrics.Y(cells.End.Row - top + 1) > box) box = 0;
        context.DrawRectangle(Brush.Parse(Theme.Surface), line,
            new Rect(0, box, Math.Min(size.Width, text.Width + 16), height));
        context.DrawText(text, new Point(8, box + 4));
    }

    private static TerminalMetrics MeasureCells(FontFaces faces, int size)
    {
        if (string.Equals(faces.Family, "Consolas", StringComparison.OrdinalIgnoreCase)) return new(size);
        using var font = new SKFont(faces.Regular, TerminalMetrics.DefaultFontSize);
        using var bold = new SKFont(faces.Bold, TerminalMetrics.DefaultFontSize);
        var ascent = Math.Ceiling(-Math.Min(font.Metrics.Ascent, bold.Metrics.Ascent));
        var descent = Math.Ceiling(Math.Max(font.Metrics.Descent, bold.Metrics.Descent));
        return new(size, Math.Max(1, font.MeasureText([font.GetGlyph('M')])),
            Math.Max(1, ascent + descent + Math.Ceiling(Math.Max(0, font.Metrics.Leading))), ascent);
    }

    private sealed class Draw(Rect bounds, TerminalFrame? frame, int offset,
        CellSelection? selection, bool focused, CursorShape? cursor, TerminalTheme theme, TerminalMetrics metrics,
        Action<TerminalFrame>? drawn,
        FontFaces fonts) : ICustomDrawOperation
    {
        private readonly FontFaces retainedFonts = fonts.Retain();
        public Rect Bounds { get; } = bounds;
        public bool HitTest(Point point) => Bounds.Contains(point);
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
        public void Dispose() => retainedFonts.Release();

        public void Render(ImmediateDrawingContext context)
        {
            var feature = context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) as ISkiaSharpApiLeaseFeature;
            using var lease = feature?.Lease();
            if (lease is null)
                return;
            TerminalPainter.Paint(lease.SkCanvas, Bounds, frame, offset, selection, focused, cursor, theme, metrics,
                retainedFonts.Regular, retainedFonts.Bold);
            if (frame is not null)
            {
                drawn?.Invoke(frame);
            }
        }
    }

    private sealed class FontFaces
    {
        private int references = 1;
        private FontFaces(string family, SKTypeface regular, SKTypeface bold)
        { Family = family; Regular = regular; Bold = bold; }
        internal string Family { get; }
        internal SKTypeface Regular { get; }
        internal SKTypeface Bold { get; }
        internal static FontFaces? Create(string family)
        {
            var regular = SKTypeface.FromFamilyName(family);
            var bold = SKTypeface.FromFamilyName(family, SKFontStyle.Bold);
            if (regular is null || bold is null || !TerminalPainter.IsMonospaced(regular) ||
                !string.Equals(regular.FamilyName, family, StringComparison.OrdinalIgnoreCase))
            { regular?.Dispose(); bold?.Dispose(); return null; }
            return new FontFaces(regular.FamilyName, regular, bold);
        }
        internal FontFaces Retain() { Interlocked.Increment(ref references); return this; }
        internal void Release()
        {
            if (Interlocked.Decrement(ref references) != 0) return;
            Regular.Dispose(); Bold.Dispose();
        }
    }
}
