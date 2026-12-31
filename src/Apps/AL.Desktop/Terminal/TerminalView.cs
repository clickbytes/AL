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

internal sealed partial class TerminalView : Control
{
    private TerminalFrame? frame;
    private CellSelection? selection;
    private double ctrlWheelRemainder;
    private CellSelection? searchMatch;
    private IPointer? selectingPointer;
    private int historyOffset;
    private int newLines;
    private bool unseenOutput;
    private TerminalMetrics metrics = TerminalMetrics.Default;
    private TerminalTheme theme = TerminalTheme.Carbon;
    private FontFaces? fonts;
    private string familyName = "Consolas";

    public TerminalView()
    {
        Focusable = true;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Ibeam);
        AcceptDrops();
    }

    internal PaneFeedback Feedback { get; } = new();
    internal bool CtrlWheelZoomEnabled { get; set; } = true;
    internal Func<Key, bool, char?> LayoutCharacter { get; set; } = KeyboardLayout.Character;
    internal Func<Key, KeyModifiers, TerminalTextSizeAction?> TextSizeKeyResolver { get; set; } = TerminalInput.TextSizeAction;
    internal event Action<TerminalTextSizeAction>? TextSizeActionRequested;
    internal void SetInputPreferences(TerminalInputOptions options)
    {
        TextSizeKeyResolver = options.Shortcuts.ResolveTerminalTextShortcut;
        CtrlWheelZoomEnabled = options.CtrlWheelZoom;
        CursorPreference = options.Cursor;
        copyOnSelect = options.CopyOnSelect;
        rightClickPaste = options.RightClickPaste;
        ctrlWheelRemainder = 0;
    }
    public bool CanWrite { get; set; }
    public TerminalTheme ColorTheme
    {
        get => theme;
        set
        {
            if (theme == value)
                return;
            theme = value;
            FollowCursor();
            InvalidateVisual();
        }
    }

    internal int TerminalFontSize
    {
        get => metrics.FontSize;
        set
        {
            if (value == metrics.FontSize) return;
            metrics = metrics with { FontSize = value };
            InvalidateVisual();
        }
    }

    internal string EffectiveFamily => familyName;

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
        InvalidateVisual();
        return true;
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

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        blink?.Stop();
        cursorHidden = false;
        fonts?.Release();
        fonts = null;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (fonts is null && !SetFontFamily(familyName) &&
            DesktopFontCatalog.Installed.TerminalFamilies.FirstOrDefault() is { } fallback)
            SetFontFamily(fallback);
        FollowCursor();
    }

    public event Func<string, Task>? Input;
    public event Func<Task>? Paste;
    public event Action<TerminalFrame>? Drawn;
    internal event Action<TerminalFrame?>? SearchFrameChanged;
    internal TerminalFrame? SearchFrame => frame;
    public (int Columns, int Rows) GridSize =>
        (Math.Clamp((int)((Bounds.Width - 2 * TerminalGrid.Inset) / metrics.CellWidth), 2, 240),
         Math.Clamp((int)((Bounds.Height - 2 * TerminalGrid.Inset) / metrics.CellHeight), 2, 100));

    public void Show(TerminalFrame? next)
    {
        if (next is null) Feedback.Reset();
        Replace(next);
    }

    private void Replace(TerminalFrame? next)
    {
        var changed = !ReferenceEquals(frame, next);
        if (next is null || frame is null || next.Alternate != frame.Alternate || next.Gap)
        {
            contextHit = null;
            historyOffset = 0;
            selection = null;
        }
        else if (next.Offset != frame.Offset)
        {
            selection = null;
            var change = next.History.Length - frame.History.Length;
            if (historyOffset != 0)
            {
                historyOffset = Math.Clamp(historyOffset + change, 0, next.History.Length);
                if (next.Columns == frame.Columns && next.Rows == frame.Rows)
                {
                    if (change > 0) newLines += change;
                    else if (change == 0 && !frame.History.SequenceEqual(next.History)) unseenOutput = true;
                }
            }
        }
        frame = next;
        if (changed) FollowCursor();
        FollowMouseSource();
        if (changed) UpdateFeedback();
        else RefreshLink();
        if (changed)
            SearchFrameChanged?.Invoke(next);
        InvalidateVisual();
    }

    private void UpdateFeedback(bool userAction = false)
    {
        RefreshLink();
        if (historyOffset == 0)
        {
            unseenOutput = false;
            newLines = 0;
        }
        Feedback.Update(frame, selection, historyOffset, userAction, newLines, unseenOutput);
    }

    internal void HighlightSearch(CellSelection? match, bool reveal = true)
    {
        searchMatch = match;
        if (match is { } hit && frame is { Alternate: false } current)
        {
            var above = hit.First.Row < current.History.Length;
            var topRow = current.History.Length - historyOffset;
            if (reveal && (hit.First.Row < topRow || hit.First.Row >= topRow + current.Rows))
                historyOffset = Math.Clamp(current.History.Length - hit.First.Row + current.Rows / 2,
                    0, current.History.Length);
            // As after a jump to a prompt: a full history drops rows, and that must not move the match.
            if (above && historyOffset != 0) pinned |= current.History.Length >= TerminalHistoryPage.Limit;
            if (reveal)
            {
                UpdateFeedback();
                // A match on the live screen needs no held view. Loaded earlier pages keep theirs.
                if (!above && !loading && current.History.Length <= TerminalHistoryPage.Limit) ResumeLive();
            }
        }
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (fonts is null) return;
        context.Custom(new Draw(new Rect(Bounds.Size), frame, historyOffset, selection, IsFocused, DrawnCursor,
            theme, metrics, Drawn, fonts));
        DrawHoveredLink(context);
        if (frame is null || searchMatch is not { } match)
            return;

        var topRow = frame.Alternate ? 0 : frame.History.Length - historyOffset;
        var row = match.First.Row - topRow;
        if (row < 0 || row >= frame.Rows)
            return;
        var first = match.First.Column;
        var width = (match.Last.Column - first + 1) * metrics.CellWidth;
        var outline = new Rect(metrics.X(first), metrics.Y(row), width, metrics.CellHeight);
        context.DrawRectangle(null, new Pen(Brush.Parse(theme.Accent), 2), outline);
    }

    protected override void OnGotFocus(GotFocusEventArgs e)
    {
        base.OnGotFocus(e);
        FollowCursor();
        InvalidateVisual();
    }

    protected override void OnLostFocus(RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        ReleaseProgramButtons();
        TrackLink(linkPointer, false);
        FollowCursor();
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        // Control+Alt is AltGr: it types text (Polish AltGr+C is a letter), so it is never Ctrl+C or Ctrl+V.
        var chord = control && !e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        if (e.Handled) return;
        if (e.Key is Key.LeftCtrl or Key.RightCtrl) TrackLink(linkPointer, true);
        if (e.Key == Key.OemPeriod && e.KeyModifiers == KeyModifiers.Control && ContextActions is { } actions &&
            frame is { Alternate: false } && InputModes.Keyboard == 0)
        {
            e.Handled = true;
            _ = UiCommand.RunAsync(actions, "Context actions");
            return;
        }
        if (e.Key == Key.Escape && Pasting)
        {
            e.Handled = true;
            pasteRun!.Cancel();
            return;
        }
        if (TextSizeActionRequested is { } changeSize && TextSizeKeyResolver(e.Key, e.KeyModifiers) is { } sizeAction &&
            !WorkspaceShortcuts.TypesText(e.Key, e.KeyModifiers, KeyboardLayout.TypesWithAltGr))
        {
            e.Handled = true;
            changeSize(sizeAction);
            return;
        }
        if ((chord && shift && e.Key == Key.V) || (shift && e.Key == Key.Insert))
        {
            e.Handled = true;
            _ = RequestPasteAsync();
            return;
        }
        if (chord && e.Key == Key.C && (selection is not null || shift))
        {
            e.Handled = true;
            _ = CopySelectionAsync();
            return;
        }
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && selection is not null)
        {
            e.Handled = true;
            selection = null;
            UpdateFeedback(userAction: true);
            InvalidateVisual();
            return;
        }
        if (shift && e.Key is Key.PageUp or Key.PageDown)
        {
            e.Handled = true;
            Scroll(e.Key == Key.PageUp ? GridSize.Rows : -GridSize.Rows);
            return;
        }
        // A full-screen program, one that asked for exact keys, and a terminal without marked prompts keep these.
        if (chord && shift && e.Key is Key.Up or Key.Down && frame is { Alternate: false } && InputModes.Keyboard == 0 &&
            unmarked != sourceId)
        {
            e.Handled = true;
            PressPromptKey(e.Key == Key.Up, KeyEncoder.Encode(e.Key, e.KeyModifiers, frame.ApplicationCursor,
                InputModes.Keyboard, InputModes.WindowsKeys));
            return;
        }
        var symbol = e.KeySymbol is [var held] && !char.IsControl(held) ? held : (char?)null;
        var text = KeyEncoder.Encode(e.Key, e.KeyModifiers, frame?.ApplicationCursor == true, InputModes.Keyboard,
            InputModes.WindowsKeys, shifted => (shifted == shift ? symbol : null) ?? LayoutCharacter(e.Key, shifted));
        if (text is null)
            return;
        e.Handled = true;
        _ = DispatchInputAsync(text);
    }

    internal bool HasSelection => frame is not null && selection is not null;
    internal bool IsScrolledBack => historyOffset > 0;
    internal Rect? CursorCell => historyOffset == 0 && frame is { CursorVisible: true } current
        ? new Rect(metrics.X(current.CursorColumn), metrics.Y(current.CursorRow), metrics.CellWidth, metrics.CellHeight)
        : null;
    internal void ScrollToBottom() => Scroll(-historyOffset);

    internal void SelectLoadedText()
    {
        if (frame is not { Rows: > 0, Columns: > 0 } current) return;
        var rows = current.Rows + (current.Alternate ? 0 : current.History.Length);
        selection = new(new(0, 0), new(rows - 1, current.Columns - 1));
        UpdateFeedback(userAction: true);
        InvalidateVisual();
    }

    internal async Task RequestPasteAsync()
    {
        if (!await AfterHeldKeysAsync()) return;
        if (CanWrite && !Pasting && Paste is { } paste) await paste();
    }

    internal Task CopySelectionAsync() => frame is not null && selection is { } range
        ? CopyAsync(TerminalGrid.Copy(frame, range)) : Task.CompletedTask;

    internal async Task CopyAsync(string text)
    {
        var operation = Feedback.Begin();
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
                throw new InvalidOperationException();
            await clipboard.SetTextAsync(text);
            Feedback.Complete(operation, "✓ " + PaneFeedback.Amount(text) + " COPIED");
        }
        catch (Exception)
        {
            Feedback.Complete(operation, "COPY FAILED", failed: true);
        }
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
        if (frame is not null && (PressLink(e) || PointerForProgram(e)))
        {
            e.Handled = true;
            return;
        }
        // The pane under the pointer gets the text.
        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed && IsPasteClick(MouseButton.Right, e.KeyModifiers))
            Focus();
        if (frame is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        Focus();
        selection = PressedSelection(Cell(e.GetPosition(this)), e.ClickCount);
        UpdateFeedback(userAction: true);
        selectingPointer = e.Pointer;
        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        TrackLink(e.GetPosition(this), e.KeyModifiers.HasFlag(KeyModifiers.Control));
        if (PointerForProgram(e))
        {
            e.Handled = true;
            return;
        }
        if (selection is { } range && selectingPointer == e.Pointer)
        {
            var next = DraggedSelection(range, Cell(e.GetPosition(this)));
            if (next == range) return;
            selection = next;
            UpdateFeedback(userAction: true);
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        // Before the base call, which opens the context menu for an unhandled right click.
        var forProgram = PointerForProgram(e);
        var paste = !forProgram && IsPasteClick(e.InitialPressMouseButton, e.KeyModifiers);
        if (forProgram || paste) contextHit = null;
        e.Handled |= forProgram || paste;
        base.OnPointerReleased(e);
        if (forProgram) return;
        if (paste)
        {
            PasteByRightClick();
            return;
        }
        if (selection is { } made && SelectsNothing(made))
        {
            selection = null;
            UpdateFeedback(userAction: true);
        }
        if (selectingPointer == e.Pointer)
        {
            CopySelected();
            e.Pointer.Capture(null);
        }
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        ReleaseProgramButtons();
        selectingPointer = null;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.Handled) return;
        if (CtrlWheelZoomEnabled && e.KeyModifiers == KeyModifiers.Control && e.Delta.Y != 0 &&
            TextSizeActionRequested is { } changeSize)
        {
            var steps = TerminalInput.ConsumeWheelSteps(e.Delta.Y, ref ctrlWheelRemainder);
            if (steps != 0)
            {
                var action = steps > 0 ? TerminalTextSizeAction.Increase : TerminalTextSizeAction.Decrease;
                for (var i = 0; i < Math.Abs(steps); i++)
                    changeSize(action);
            }
            e.Handled = true;
            return;
        }
        ctrlWheelRemainder = 0;
        if (WheelForProgram(e))
        {
            e.Handled = true;
            return;
        }
        // Some platforms turn the wheel sideways while Shift is down.
        Scroll((int)Math.Round((e.Delta.Y == 0 && e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? e.Delta.X : e.Delta.Y) * 3));
        e.Handled = true;
    }

    internal Task DispatchInputAsync(string text)
    {
        if (!CanWrite)
            return Task.CompletedTask;
        if (Pasting)
        {
            Feedback.Announce("PASTE IN PROGRESS · ESC CANCELS", failed: true);
            return Task.CompletedTask;
        }
        if (Held is { } waiting)
        {
            waiting.Keys.Add((text, false));
            return Task.CompletedTask;
        }
        // The PTY will invalidate the view when it echoes. Avoid repainting the old frame.
        if (historyOffset != 0 || selection is not null)
        {
            ResumeLive();
            historyOffset = 0;
            selection = null;
            UpdateFeedback(userAction: true);
            InvalidateVisual();
        }
        // Reports that still wait go first, so that the program sees everything in order.
        if (mouseOutbox?.Take() is { } reports) _ = Input?.Invoke(reports);
        return Input?.Invoke(text) ?? Task.CompletedTask;
    }

    private void Scroll(int rows)
    {
        if (frame is null || frame.Alternate)
            return;
        var wanted = historyOffset + rows;
        historyOffset = Math.Clamp(wanted, 0, frame.History.Length);
        if (historyOffset == 0) ResumeLive();
        else if (rows > 0 && (historyOffset == frame.History.Length || !pinned))
            _ = LoadEarlierAsync(Math.Max(0, wanted - historyOffset));
        UpdateFeedback(userAction: true);
        InvalidateVisual();
    }

    private CellPoint Cell(Point position)
    {
        var history = frame!.Alternate ? 0 : frame.History.Length;
        return new CellPoint(
            history - historyOffset + Math.Clamp((int)((position.Y - TerminalGrid.Inset) / metrics.CellHeight), 0, frame.Rows - 1),
            Math.Clamp((int)((position.X - TerminalGrid.Inset) / metrics.CellWidth), 0, frame.Columns - 1));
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
            using var lease = (context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature)) as ISkiaSharpApiLeaseFeature)?.Lease();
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
