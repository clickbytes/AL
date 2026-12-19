using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace AL.Desktop;

internal sealed class TerminalView : Control
{
    private TerminalFrame? frame;
    private CellSelection? selection;
    private IPointer? selectingPointer;
    private int historyOffset;

    public TerminalView()
    {
        Focusable = true;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Ibeam);
    }

    public bool CanWrite { get; set; }
    public event Func<string, Task>? Input;
    public event Action? Paste;
    public event Action<TerminalFrame>? Drawn;
    internal Action<TerminalFrame, SKSurface?, SKMatrix, long>? PerfDrawn { get; set; }
    public (int Columns, int Rows) GridSize =>
        (Math.Clamp((int)((Bounds.Width - 2 * TerminalGrid.Inset) / TerminalGrid.CellWidth), 2, 240),
         Math.Clamp((int)((Bounds.Height - 2 * TerminalGrid.Inset) / TerminalGrid.CellHeight), 2, 100));

    public void Show(TerminalFrame? next)
    {
        if (next is null || frame is null || next.Alternate != frame.Alternate || next.Gap)
        {
            historyOffset = 0;
            selection = null;
        }
        else if (next.Offset != frame.Offset)
        {
            selection = null;
            var change = next.History.Length - frame.History.Length;
            if (historyOffset != 0)
                historyOffset = Math.Clamp(historyOffset + change, 0, next.History.Length);
        }
        frame = next;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context) => context.Custom(
        new Draw(new Rect(Bounds.Size), frame, historyOffset, selection, IsFocused, Drawn, PerfDrawn));

    protected override void OnGotFocus(GotFocusEventArgs e)
    {
        base.OnGotFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostFocus(RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if ((control && shift && e.Key == Key.V) || (shift && e.Key == Key.Insert))
        {
            e.Handled = true;
            if (CanWrite)
                Paste?.Invoke();
            return;
        }
        if (control && e.Key == Key.C && (selection is not null || shift))
        {
            e.Handled = true;
            if (frame is not null && selection is { } range)
                _ = TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(TerminalGrid.Copy(frame, range));
            return;
        }
        if (shift && e.Key is Key.PageUp or Key.PageDown)
        {
            e.Handled = true;
            Scroll(e.Key == Key.PageUp ? GridSize.Rows : -GridSize.Rows);
            return;
        }
        var text = TerminalInput.Encode(e.Key, e.KeyModifiers, frame?.ApplicationCursor == true);
        if (text is null)
            return;
        e.Handled = true;
        _ = DispatchInputAsync(text);
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (!string.IsNullOrEmpty(e.Text) && !e.Text.Any(char.IsControl))
        {
            e.Handled = true;
            _ = DispatchInputAsync(e.Text);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (frame is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        Focus();
        var cell = Cell(e.GetPosition(this));
        selection = new CellSelection(cell, cell);
        selectingPointer = e.Pointer;
        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (selection is { } range && selectingPointer == e.Pointer)
        {
            selection = range with { End = Cell(e.GetPosition(this)) };
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (selection is { Start: var start, End: var end } && start == end)
            selection = null;
        if (selectingPointer == e.Pointer)
            e.Pointer.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        selectingPointer = null;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Scroll((int)Math.Round(e.Delta.Y * 3));
        e.Handled = true;
    }

    internal Task DispatchInputAsync(string text)
    {
        if (!CanWrite)
            return Task.CompletedTask;
        // The PTY will invalidate the view when it echoes. Avoid repainting the old frame.
        if (historyOffset != 0 || selection is not null)
        {
            historyOffset = 0;
            selection = null;
            InvalidateVisual();
        }
        return Input?.Invoke(text) ?? Task.CompletedTask;
    }

    private void Scroll(int rows)
    {
        if (frame is null || frame.Alternate)
            return;
        historyOffset = Math.Clamp(historyOffset + rows, 0, frame.History.Length);
        InvalidateVisual();
    }

    private CellPoint Cell(Point position)
    {
        var history = frame!.Alternate ? 0 : frame.History.Length;
        return new CellPoint(
            history - historyOffset + Math.Clamp((int)((position.Y - TerminalGrid.Inset) / TerminalGrid.CellHeight), 0, frame.Rows - 1),
            Math.Clamp((int)((position.X - TerminalGrid.Inset) / TerminalGrid.CellWidth), 0, frame.Columns - 1));
    }

    private sealed class Draw(Rect bounds, TerminalFrame? frame, int offset,
        CellSelection? selection, bool focused, Action<TerminalFrame>? drawn,
        Action<TerminalFrame, SKSurface?, SKMatrix, long>? perfDrawn) : ICustomDrawOperation
    {
        public Rect Bounds { get; } = bounds;
        public bool HitTest(Point point) => Bounds.Contains(point);
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
        public void Dispose() { }

        public void Render(ImmediateDrawingContext context)
        {
            using var lease = (context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) as ISkiaSharpApiLeaseFeature)?.Lease();
            if (lease is null)
                return;
            TerminalPainter.Paint(lease.SkCanvas, Bounds, frame, offset, selection, focused);
            if (frame is not null)
            {
                if (perfDrawn is not null)
                    perfDrawn(frame, lease.SkSurface, lease.SkCanvas.TotalMatrix, System.Diagnostics.Stopwatch.GetTimestamp());
                drawn?.Invoke(frame);
            }
        }
    }
}
