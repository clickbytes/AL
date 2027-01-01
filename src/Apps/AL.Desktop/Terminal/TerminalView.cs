using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>
/// The control that draws a terminal and takes its input. It raises the events, and each of them goes to the class that
/// decides about it. The habits of other terminals are kept: words and rows by clicks, the clipboard by the mouse and
/// dropped files.
/// </summary>
internal sealed class TerminalView : Control
{
    private static readonly Cursor TextCursor = new(StandardCursorType.Ibeam);
    private static readonly Cursor LinkCursor = new(StandardCursorType.Hand);
    private readonly TerminalSurface surface;
    private readonly TerminalCursorBlink blink;
    private readonly TerminalSelection selection;
    private readonly TerminalScrollback scrollback;
    private readonly TerminalLinkHover links;
    private readonly TerminalPromptJumps prompts;
    private readonly TerminalPointer pointer;
    private readonly TerminalKeys keys;
    private readonly TerminalClipboard clipboard;
    private readonly TerminalContextText contextText;

    public TerminalView()
    {
        Focusable = true;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Ibeam);
        var outbox = new MouseOutbox(SendAsync);
        surface = new(InvalidateVisual);
        blink = new(surface, () => IsFocused, () => VisualRoot is not null, InvalidateVisual);
        selection = new(surface);
        scrollback = new(surface, selection, Feedback, new ScrollbackHooks
        {
            Replaced = FrameReplaced,
            RefreshLink = RefreshLink,
            SearchFrameChanged = next => SearchFrameChanged?.Invoke(next),
            Redraw = InvalidateVisual
        });
        links = new(surface, scrollback, Feedback, () => Focus(), ConfirmLinkAsync, ShowHover);
        contextText = new(surface, selection, scrollback, links);
        clipboard = new(Feedback, () => TopLevel.GetTopLevel(this)?.Clipboard);
        prompts = new(surface, scrollback, Feedback, DispatchInputAsync);
        pointer = new(surface, selection, scrollback, outbox, Feedback, new TerminalPointerHooks
        {
            CanWrite = () => CanWrite,
            Pasting = () => Pasting,
            Modes = () => InputModes,
            Focus = () => Focus(),
            Capture = (device, take) => ((IPointer)device).Capture(take ? this : null),
            Type = DispatchInputAsync,
            Released = releases => _ = ButtonsReleased?.Invoke(releases),
            Paste = RequestPasteAsync,
            Copy = CopySelectionAsync,
            Redraw = InvalidateVisual
        });
        keys = new(surface, selection, scrollback, prompts, outbox, Feedback, new TerminalKeyHooks
        {
            CanWrite = () => CanWrite,
            Send = SendAsync,
            Paste = () => Paste,
            ContextActions = () => ContextActions,
            TextSize = () => TextSizeActionRequested,
            CopySelection = CopySelectionAsync,
            PageRows = () => GridSize.Rows,
            FollowMouse = pointer.FollowSource,
            Redraw = InvalidateVisual
        });
        TerminalDrop.Accept(this, () => FilesDropped is not null, InsertPathsAsync);
    }

    public event Func<string, Task>? Input;
    public event Func<Task>? Paste;
    public event Action<TerminalFrame>? Drawn;
    internal event Action<TerminalFrame?>? SearchFrameChanged;
    internal event Action<TerminalTextSizeAction>? TextSizeActionRequested;
    /// <summary>Files or folders were dropped here. The owner of the pane knows the shell and types them.</summary>
    internal event Func<IReadOnlyList<string>, Task>? FilesDropped;
    /// <summary>
    /// Releases of buttons that the program still sees as pressed. They also go out while a dialog blocks input.
    /// </summary>
    internal event Func<string, Task>? ButtonsReleased;

    internal PaneFeedback Feedback { get; } = new();
    public bool CanWrite { get; set; }
    internal Func<Task>? ContextActions { get; set; }

    public TerminalTheme ColorTheme
    {
        get => surface.Theme;
        set
        {
            if (surface.Theme == value)
                return;
            surface.Theme = value;
            blink.Follow();
            InvalidateVisual();
        }
    }

    internal int TerminalFontSize { get => surface.FontSize; set => surface.FontSize = value; }
    internal string EffectiveFamily => surface.Family;
    internal bool SetFontFamily(string? family) => surface.SetFontFamily(family);
    /// <summary>The font faces that the view draws with. A detached view holds none.</summary>
    internal object? FontFaces => surface.Faces;

    internal CursorPreference CursorPreference { get => blink.Preference; set => blink.Preference = value; }
    internal bool CtrlWheelZoomEnabled { get => pointer.CtrlWheelZoom; set => pointer.CtrlWheelZoom = value; }
    internal Func<Key, bool, char?> LayoutCharacter
    {
        get => keys.LayoutCharacter;
        set => keys.LayoutCharacter = value;
    }

    internal void SetInputPreferences(TerminalInputOptions options)
    {
        keys.TextSizeKeys = options.Shortcuts.ResolveTerminalTextShortcut;
        CtrlWheelZoomEnabled = options.CtrlWheelZoom;
        CursorPreference = options.Cursor;
        selection.CopyOnSelect = options.CopyOnSelect;
        pointer.RightClickPaste = options.RightClickPaste;
        pointer.ForgetWheel();
    }

    internal TerminalFrame? SearchFrame => surface.Frame;
    public (int Columns, int Rows) GridSize => surface.GridSize(Bounds.Size);
    /// <summary>The grid that the view would have at this size.</summary>
    internal (int Columns, int Rows) GridFor(Size size) => surface.GridSize(size);
    public void Show(TerminalFrame? next) => scrollback.Show(next);
    internal void ShowLive(SessionController controller) => scrollback.ShowLive(controller);
    internal TerminalInputModes InputModes => scrollback.InputModes;
    internal bool CanLoadEarlier => scrollback.CanLoadEarlier;
    internal Task LoadEarlierAsync(int overshoot = 0, string? find = null, Func<bool>? stillCurrent = null,
        int wanted = 0) => scrollback.LoadEarlierAsync(overshoot, find, stillCurrent, wanted);
    internal bool IsScrolledBack => scrollback.Offset > 0;
    /// <summary>How many rows the view is above the live screen.</summary>
    internal int HistoryOffset => scrollback.Offset;
    internal void ScrollToBottom() => scrollback.ScrollToBottom();
    internal Rect? CursorCell => scrollback.Offset == 0 && surface.Frame is { CursorVisible: true } current
        ? surface.CellBounds(current.CursorRow, current.CursorColumn) : null;

    internal void HighlightSearch(CellSelection? match, bool reveal = true)
    {
        surface.SearchMatch = match;
        if (match is { } hit) scrollback.Reveal(hit, reveal);
        InvalidateVisual();
    }

    internal bool HasSelection => surface.Frame is not null && selection.Exists;
    internal string? SelectedContext() => selection.Context();

    internal void SelectLoadedText()
    {
        if (!selection.SelectAll()) return;
        scrollback.Report(userAction: true);
        InvalidateVisual();
    }

    internal string ContextText(LocationHit? hit, bool fromMenu) => contextText.For(hit, fromMenu);

    internal LinkHit? ContextLink => links.ContextLink;
    internal LocationHit? TakeContextHit() => links.TakeContextHit();
    internal LocationHit? HoveredLocation() => links.Hovered();
    internal Func<TerminalLocation, Task>? OpenPath { get => links.OpenPath; set => links.OpenPath = value; }
    internal Action<string> OpenTarget { get => links.OpenTarget; set => links.OpenTarget = value; }
    internal string? HoveredTarget => links.Hover?.Target;
    internal IReadOnlyList<LocationHit> VisibleLocations() => links.Visible();
    internal Task<IReadOnlyList<OutputDiagnostic>> ReadOutputDiagnosticsAsync() =>
        OutputDiagnostics.ScanAsync(surface.Frame, links.ProgramLinks, scrollback.Offset);
    internal static LinkDecision? Decide(LinkHit link) => TerminalLinkHover.Decide(link);
    internal Task OpenLinkAsync(LinkHit link) => links.OpenAsync(link);

    // A refused address can be anything, such as a command, and the screen does not show it.
    internal Task CopyLinkAsync(LinkHit link)
    {
        if (Decide(link) is { } decision) return CopyAsync(decision.Target);
        Feedback.Announce("LINK NOT COPIED · WEB ADDRESSES ONLY", failed: true);
        return Task.CompletedTask;
    }

    internal Func<SessionController, SessionTarget, string, Task<bool>> PasteWrite
    {
        get => keys.PasteWrite;
        set => keys.PasteWrite = value;
    }

    internal bool Pasting => keys.Pasting;
    internal TerminalKeys.PasteRun BeginPaste(CancellationTokenSource cancel) => keys.BeginPaste(cancel);
    internal Task RequestPasteAsync() => keys.RequestPasteAsync();
    internal Task DispatchInputAsync(string text) => keys.TypeAsync(text);
    internal Task InsertPathsAsync(IReadOnlyList<string> paths) => FilesDropped?.Invoke(paths) ?? Task.CompletedTask;

    /// <summary>The jumps between marked prompts and the keys that wait for them.</summary>
    internal TerminalPromptJumps PromptJumps => prompts;
    internal TimeSpan PromptKeyHold { get => prompts.KeyHold; set => prompts.KeyHold = value; }
    internal Task<bool> AfterHeldKeysAsync() => prompts.AfterHeldKeysAsync();
    internal Task JumpToPromptAsync(bool previous) => prompts.JumpAsync(previous);

    internal Task CopySelectionAsync() => selection.Text is { } text ? CopyAsync(text) : Task.CompletedTask;

    internal Task CopyAsync(string text) => clipboard.CopyAsync(text);

    public override void Render(DrawingContext context) => surface.Render(context, Bounds.Size, scrollback.Offset,
        selection.Range, IsFocused, blink.Shown, Drawn, links.Hover);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        surface.LoadFonts();
        blink.Follow();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        blink.Stop();
        surface.ReleaseFonts();
    }

    protected override void OnGotFocus(GotFocusEventArgs e)
    {
        base.OnGotFocus(e);
        blink.Follow();
        InvalidateVisual();
    }

    protected override void OnLostFocus(RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        pointer.ReleaseButtons();
        links.Hold(false);
        blink.Follow();
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.Key is Key.LeftCtrl or Key.RightCtrl) links.Hold(true);
        e.Handled = keys.Press(e.Key, e.KeyModifiers, e.KeySymbol);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        // Windows opens a menu when Shift+F10 is released. A program that can be typed to has had the key.
        if (CanWrite && e.Key == Key.F10 && e.KeyModifiers == KeyModifiers.Shift) e.Handled = true;
        base.OnKeyUp(e);
        if (e.Key is Key.LeftCtrl or Key.RightCtrl) links.Hold(false);
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (keys.Text(e.Text)) e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (surface.Frame is not null && (PressLink(e) || ForProgram(e)))
        {
            e.Handled = true;
            return;
        }
        var buttons = e.GetCurrentPoint(this).Properties;
        // The pane under the pointer gets the text.
        if (buttons.IsRightButtonPressed && pointer.IsPasteClick(MouseButton.Right, e.KeyModifiers))
            Focus();
        if (surface.Frame is null || !buttons.IsLeftButtonPressed)
            return;
        Focus();
        pointer.StartSelection(e.GetPosition(this), e.ClickCount, e.Pointer);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        links.Track(e.GetPosition(this), e.KeyModifiers.HasFlag(KeyModifiers.Control));
        if (ForProgram(e))
            e.Handled = true;
        else
            pointer.DragSelection(e.GetPosition(this), e.Pointer);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        // Before the base call, which opens the context menu for an unhandled right click.
        var forProgram = ForProgram(e);
        var paste = !forProgram && pointer.IsPasteClick(e.InitialPressMouseButton, e.KeyModifiers);
        if (forProgram || paste) links.ForgetContextHit();
        e.Handled |= forProgram || paste;
        base.OnPointerReleased(e);
        if (forProgram) return;
        if (paste)
        {
            pointer.PasteByRightClick();
            return;
        }
        pointer.FinishSelection(e.Pointer);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        pointer.ReleaseButtons();
        pointer.EndSelection();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.Handled) return;
        pointer.Wheel(e.Delta, e.KeyModifiers, e.GetPosition(this), TextSizeActionRequested);
        e.Handled = true;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        links.ForgetContextHit();
        links.Track(null, false);
    }

    /// <returns>True when the press was a click on a link.</returns>
    private bool PressLink(PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        return links.Press(point.Properties.PointerUpdateKind, point.Properties.IsRightButtonPressed, point.Position,
            e.KeyModifiers);
    }

    private bool ForProgram(PointerEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        return pointer.ForProgram(point.Properties.PointerUpdateKind, point.Position, e.KeyModifiers, e.Pointer);
    }

    // Another frame is on the screen: the cursor, the mouse of the program and the notices of the pane follow it.
    private void FrameReplaced(FrameChange change)
    {
        if (change.Reset) links.ForgetContextHit();
        if (change.Changed) blink.Follow();
        pointer.FollowSource();
        if (change.Changed) scrollback.Report();
        else links.Refresh();
        if (change.Changed) SearchFrameChanged?.Invoke(change.Next);
        InvalidateVisual();
    }

    private Task SendAsync(string text) => Input?.Invoke(text) ?? Task.CompletedTask;

    private void RefreshLink() => links.Refresh();

    private void ShowHover(LinkHover? hover)
    {
        Cursor = hover is null ? TextCursor : LinkCursor;
        InvalidateVisual();
    }

    private async Task<bool> ConfirmLinkAsync(string target) =>
        TopLevel.GetTopLevel(this) is Window window && await ConfirmationDialog.ShowAsync(window, ColorTheme,
            "Open another address?", "The link text shows a different address. This opens:\n\n" + target, "Open",
            ConfirmationKind.Neutral);
}
