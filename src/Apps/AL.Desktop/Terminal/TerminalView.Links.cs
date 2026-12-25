using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>Links under the pointer: Ctrl shows where one leads, and Ctrl+click opens it.</summary>
internal sealed partial class TerminalView
{
    private sealed record LinkHover(LinkHit Link, string Target);

    private static readonly Cursor TextCursor = new(StandardCursorType.Ibeam);
    private static readonly Cursor LinkCursor = new(StandardCursorType.Hand);
    private Point? linkPointer;
    private bool linkKey;
    private LinkHover? hover;

    /// <summary>The link under the last right click, for the context menu.</summary>
    internal LinkHit? ContextLink { get; private set; }
    internal Action<string> OpenTarget { get; set; } = LinkLauncher.Open;
    internal string? HoveredTarget => hover?.Target;

    private LinkHit? LinkAt(Point position)
    {
        if (frame is null || position.X < TerminalGrid.Inset || position.Y < TerminalGrid.Inset ||
            position.X >= metrics.X(frame.Columns) || position.Y >= metrics.Y(frame.Rows)) return null;
        // The links of the program belong to the live frame, not to an older one that is kept for scrolling.
        var links = source?.Frame?.Offset == frame.Offset ? source.Signals.Links : null;
        return TerminalLinks.Find(frame, links, Cell(position));
    }

    private static LinkDecision? Decide(LinkHit link) =>
        LinkPolicy.Check(link.Address, link.FromProgram ? link.Text : null);

    private void TrackLink(Point? position, bool control)
    {
        linkPointer = position;
        linkKey = control;
        RefreshLink();
    }

    private void RefreshLink()
    {
        var next = linkKey && linkPointer is { } position && LinkAt(position) is { } link &&
            Decide(link) is { } decision ? new LinkHover(link, decision.Target) : null;
        if (next == hover) return;
        hover = next;
        Cursor = next is null ? TextCursor : LinkCursor;
        InvalidateVisual();
    }

    /// <returns>True when the press was a click on a link.</returns>
    private bool PressLink(PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (point.Properties.IsRightButtonPressed) ContextLink = LinkAt(point.Position);
        if (point.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed ||
            !e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Alt) ||
            LinkAt(point.Position) is not { } link) return false;
        Focus();
        _ = OpenLinkAsync(link);
        return true;
    }

    internal async Task OpenLinkAsync(LinkHit link)
    {
        var operation = Feedback.Begin();
        if (Decide(link) is not { } decision)
        {
            Feedback.Complete(operation, "LINK NOT OPENED · WEB ADDRESSES ONLY", failed: true);
            return;
        }
        try
        {
            if (decision.Confirm && (TopLevel.GetTopLevel(this) is not Window window ||
                !await ConfirmationDialog.ShowAsync(window, ColorTheme, "Open another address?",
                    "The link text shows a different address. This opens:\n\n" + decision.Target, "Open",
                    ConfirmationKind.Neutral))) return;
            OpenTarget(decision.Target);
        }
        catch (Exception)
        {
            Feedback.Complete(operation, "LINK NOT OPENED", failed: true);
        }
    }

    // A refused address can be anything, such as a command, and the screen does not show it.
    internal Task CopyLinkAsync(LinkHit link)
    {
        if (Decide(link) is { } decision) return CopyAsync(decision.Target);
        Feedback.Announce("LINK NOT COPIED · WEB ADDRESSES ONLY", failed: true);
        return Task.CompletedTask;
    }

    // The host is always shown whole, because it says where the link leads.
    internal static string Shorten(string target)
    {
        const int pathLimit = 160;
        var path = target.IndexOfAny(['/', '?', '#'], target.IndexOf("://", StringComparison.Ordinal) + 3);
        return path < 0 || target.Length - path <= pathLimit ? target : target[..(path + pathLimit)] + "…";
    }

    // The underline and the address are drawn by the view, so that the address is read before it is opened.
    private void DrawHoveredLink(DrawingContext context)
    {
        if (hover is not { } shown || frame is null) return;
        var top = (frame.Alternate ? 0 : frame.History.Length) - historyOffset;
        var cells = shown.Link.Cells;
        var line = new Pen(Brush.Parse(theme.Accent), 1);
        for (var row = Math.Max(cells.Start.Row, top); row <= Math.Min(cells.End.Row, top + frame.Rows - 1); row++)
        {
            var from = row == cells.Start.Row ? cells.Start.Column : 0;
            var to = row == cells.End.Row ? cells.End.Column + 1 : frame.Columns;
            var y = metrics.Y(row - top) + metrics.CellHeight - 1.5;
            context.DrawLine(line, new Point(metrics.X(from), y), new Point(metrics.X(to), y));
        }

        var text = new FormattedText(Shorten(shown.Target), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(familyName), 12, Brush.Parse(theme.Text))
        {
            MaxTextWidth = Math.Max(1, Bounds.Width - 16)
        };
        // At the bottom, unless that would cover the link itself.
        var height = text.Height + 8;
        var box = Math.Max(0, Bounds.Height - height);
        if (metrics.Y(cells.End.Row - top + 1) > box) box = 0;
        context.DrawRectangle(Brush.Parse(theme.Surface), line,
            new Rect(0, box, Math.Min(Bounds.Width, text.Width + 16), height));
        context.DrawText(text, new Point(8, box + 4));
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        // Windows opens a menu when Shift+F10 is released. A program that can be typed to has had the key.
        if (CanWrite && e.Key == Key.F10 && e.KeyModifiers == KeyModifiers.Shift) e.Handled = true;
        base.OnKeyUp(e);
        if (e.Key is Key.LeftCtrl or Key.RightCtrl) TrackLink(linkPointer, false);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ContextLink = null;
        TrackLink(null, false);
    }
}
