using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

// The terminal continues to paint its own frames. This layer has no path to the PTY.
internal sealed class VoiceOverlay : Canvas
{
    private readonly TerminalView view;
    private readonly Border outline;
    private readonly bool reduced;
    private readonly VoiceRecordingBorder recording;
    private readonly Canvas pane = new() { Name = "VoicePane", ClipToBounds = true };
    private readonly Border mic = new() { Name = "VoiceMic", Child = WorkspaceStyle.Icon(WorkspaceIcon.Microphone) };
    private readonly Canvas preview = new() { ClipToBounds = true };
    private readonly TextBlock words = new() { Name = "VoiceGhost", TextWrapping = TextWrapping.Wrap };
    private readonly Border strip;
    private readonly Ellipse dot = new() { Name = "VoiceDot", Width = 8, Height = 8 };
    private readonly TextBlock state = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock clock = new() { Name = "VoiceClock", VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock destination = new()
    {
        Name = "VoiceDestination", MaxWidth = 210, TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly VoiceMeter meter;
    private readonly Button stop;
    private readonly Button edit;
    private readonly Button cancel;
    private bool appending;
    private (Rect Outline, Rect Viewport, Rect? Cell)? placement;

    internal VoiceOverlay(VoiceTarget target, Action finish, Action review, Action discard)
    {
        view = target.View;
        outline = target.Outline;
        Focusable = true;
        var theme = view.ColorTheme;
        reduced = target.ReducedEffects || theme.Name == "Contrast";
        recording = new VoiceRecordingBorder(theme.IsLight, reduced);
        var foreground = Brush.Parse(theme.Text);
        var accent = Brush.Parse(theme.Accent);
        var red = Brush.Parse(theme.IsLight ? "#B01832" : "#FF6679");
        meter = new VoiceMeter(accent);
        words.FontFamily = new FontFamily(view.EffectiveFamily);
        words.FontSize = view.TerminalFontSize;
        words.Foreground = Brush.Parse(theme.Muted);
        mic.SetValue(TextElement.ForegroundProperty, accent);
        mic.Background = words.Background = Brush.Parse(theme.Background);
        dot.Fill = red;
        state.Foreground = accent;
        AutomationProperties.SetLiveSetting(state, AutomationLiveSetting.Polite);
        clock.Foreground = foreground;
        destination.Text = target.Label;
        destination.Foreground = Brush.Parse(theme.Muted);
        ToolTip.SetTip(destination, target.Label);
        stop = WorkspaceButtonStyle.CreateThemed("Stop", WorkspaceButtonVariant.Secondary, theme);
        stop.Name = "VoiceStop";
        stop.Click += (_, _) => finish();
        edit = WorkspaceButtonStyle.CreateThemed("Edit", WorkspaceButtonVariant.Secondary, theme);
        edit.Name = "VoiceEdit";
        ToolTip.SetTip(edit, "Review or add more before inserting · Shift+Enter");
        edit.Click += (_, _) => review();
        cancel = WorkspaceButtonStyle.CreateThemed(WorkspaceStyle.Icon(WorkspaceIcon.Close), WorkspaceButtonVariant.Secondary, theme);
        cancel.Name = "VoiceCancel";
        AutomationProperties.SetName(cancel, "Discard STT draft");
        ToolTip.SetTip(cancel, "Discard STT draft · Esc");
        cancel.Click += (_, _) => discard();
        strip = new Border
        {
            Name = "VoiceStatus", Background = Brush.Parse(theme.Surface), BorderBrush = Brush.Parse(theme.Border),
            BorderThickness = new Thickness(1), Padding = new Thickness(9, 4, 4, 4),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 7,
                Children = { dot, state, clock, meter, destination, stop, edit, cancel }
            }
        };
        preview.Children.Add(words);
        pane.Children.AddRange([mic, preview, strip]);
        SetRight(strip, 6);
        Children.Add(pane);
        Children.Add(recording);
        LayoutUpdated += (_, _) => Place();
        AttachedToVisualTree += (_, _) => view.SearchFrameChanged += FrameChanged;
        DetachedFromVisualTree += (_, _) => view.SearchFrameChanged -= FrameChanged;
    }

    private void FrameChanged(TerminalFrame? frame) => Place();

    internal void Begin(bool append)
    {
        appending = append;
        placement = null;
        words.Text = "Starting microphone…";
        state.Text = "Starting";
        state.Foreground = Brush.Parse(view.ColorTheme.Accent);
        dot.IsVisible = meter.IsVisible = clock.IsVisible = stop.IsVisible = edit.IsVisible = false;
        meter.Reset();
        Place();
        Focus();
    }

    internal void Listening(string backend)
    {
        words.Text = "Listening…";
        state.Text = "REC · " + backend;
        state.Foreground = dot.Fill;
        recording.Begin();
        var hint = appending ? "Stop and return to your draft · Enter" :
            $"Stop and insert into {destination.Text} without sending · Enter   Edit first · Shift+Enter";
        ToolTip.SetTip(stop, hint);
        AutomationProperties.SetName(stop, hint);
        dot.IsVisible = stop.IsVisible = true;
        stop.Focus();
        Tick(0);
        Place(force: true);
    }

    internal void Tick(double seconds)
    {
        clock.Text = $"00:{(int)seconds:00} / 30";
        dot.Opacity = reduced ? 1 : .72 + .28 * Math.Cos(seconds * Math.PI * 2);
    }

    internal void Stopping()
    {
        state.Text = dot.IsVisible ? "REC · Stopping…" : "Cancelling…";
        stop.IsVisible = edit.IsVisible = meter.IsVisible = clock.IsVisible = false;
        Focus();
        strip.Measure(Size.Infinity);
    }

    internal void Finishing(bool insert = false)
    {
        state.Text = insert ? "Transcribing · insert" : "Transcribing · draft";
        state.Foreground = Brush.Parse(view.ColorTheme.Accent);
        dot.IsVisible = meter.IsVisible = clock.IsVisible = stop.IsVisible = edit.IsVisible = false;
        Focus();
        Place(force: true);
    }

    internal void KeepDraft()
    {
        if (!dot.IsVisible && !stop.IsVisible) state.Text = "Transcribing · draft";
    }

    internal void Ready(string text)
    {
        state.Text = "Draft";
        state.Foreground = Brush.Parse(view.ColorTheme.Accent);
        stop.IsVisible = true;
        var hint = $"Insert into {destination.Text} without sending · Enter";
        ToolTip.SetTip(stop, hint);
        AutomationProperties.SetName(stop, hint);
        ShowWords(text);
        stop.Focus();
    }

    internal void EndedEarly() => state.Text = "Draft · ended early";

    internal void ShowLevel(int percent)
    {
        meter.Push(percent);
        recording.ShowLevel(percent);
    }

    internal bool CancelFocused => cancel.IsFocused;
    internal bool EditFocused => edit.IsFocused;

    internal void ShowWords(string text)
    {
        words.Text = string.IsNullOrWhiteSpace(text) ? "Listening…" : text;
        Place(force: true);
    }

    // Re-evaluate only when a frame, viewport or preview actually changes.
    internal void Place(bool force = false)
    {
        // The red stroke covers the pane's focus outline, including the header and footer.
        // Cursor feedback stays in the smaller text viewport. Neither changes the PTY size.
        if (!outline.IsEffectivelyVisible || outline.TranslatePoint(default, this) is not { } corner ||
            view.TranslatePoint(default, this) is not { } origin)
        {
            placement = null;
            pane.IsVisible = recording.IsVisible = false;
            return;
        }
        var bounds = new Rect(corner, outline.Bounds.Size);
        var size = view.Bounds.Size;
        var cursor = view.CursorCell;
        var next = (bounds, new Rect(origin, size), cursor);
        if (!force && placement == next) return;
        placement = next;
        SetLeft(recording, bounds.X);
        SetTop(recording, bounds.Y);
        recording.Width = bounds.Width;
        recording.Height = bounds.Height;
        recording.IsVisible = dot.IsVisible;
        pane.IsVisible = true;
        SetLeft(pane, origin.X);
        SetTop(pane, origin.Y);
        pane.Width = size.Width;
        pane.Height = size.Height;
        var width = size.Width;
        var height = size.Height;
        var line = Math.Max(18, cursor?.Height ?? view.TerminalFontSize * 1.4);
        var visible = cursor is { } c && new Rect(size).Contains(c);
        var x = visible ? cursor!.Value.X : TerminalGrid.Inset;
        var y = visible ? cursor!.Value.Y : Math.Max(0, height - line - TerminalGrid.Inset);
        mic.Width = 18;
        mic.Height = line;
        SetLeft(mic, Math.Min(x, Math.Max(0, width - mic.Width)));
        SetTop(mic, y);

        // At a right edge keep the mic anchored and use the next free line.
        var left = x + mic.Width + 2;
        var separate = width - left < Math.Min(160, width / 2);
        if (separate) left = TerminalGrid.Inset;
        var room = Math.Max(1, width - left - TerminalGrid.Inset);
        words.LineHeight = line;
        words.MaxWidth = room;
        words.Measure(new Size(room, double.PositiveInfinity));
        var lines = Math.Clamp(Math.Floor((height - 44) / line), 1, 3);
        preview.Width = room;
        preview.Height = Math.Min(lines * line, words.DesiredSize.Height);
        // Long prompts show the newest lines. Review always has the entire draft.
        SetTop(words, preview.Height - words.DesiredSize.Height);
        var top = y + (separate ? line : 0);
        if (top + preview.Height > height)
            top = Math.Max(0, y + (separate ? 0 : line) - preview.Height);
        SetLeft(preview, left);
        SetTop(preview, top);
        stop.Content = !dot.IsVisible ? "Insert" : appending || width < 325 ? "Stop" : "Stop & insert";
        destination.IsVisible = width >= 660;
        edit.IsVisible = stop.IsVisible && !appending && width >= 260;
        meter.IsVisible = !reduced && dot.IsVisible && stop.IsVisible && width >= 280;
        clock.IsVisible = dot.IsVisible && stop.IsVisible && width >= 408;
        strip.Measure(Size.Infinity);
        SetTop(strip, Math.Min(y, top) >= 44 ? 6 : Math.Max(0, height - 38));
    }
}
