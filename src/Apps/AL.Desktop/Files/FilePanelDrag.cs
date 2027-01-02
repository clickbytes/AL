using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace AL.Desktop;

/// <summary>In-window drag only. Dropping asks the same transfer question as F5 or F6.</summary>
internal sealed class FilePanelDrag
{
    private readonly FilesView owner;
    private readonly Func<bool> enabled;
    private readonly Action<string> hint;
    private readonly Action<bool> transfer;
    private Drag? pending;
    private bool dragging;

    private sealed record Drag(IPointer Pointer, Point Start, FilePanel Source, FilePanel Target, FileEntry Row,
        string? Folder, string? Destination);

    internal FilePanelDrag(FilesView owner, FilePanel left, FilePanel right, Func<bool> enabled,
        Action<string> hint, Action<bool> transfer)
    {
        this.owner = owner;
        this.enabled = enabled;
        this.hint = hint;
        this.transfer = transfer;
        owner.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (e.Source is not Visual source || e.Pointer.Type != PointerType.Mouse || !enabled() ||
                !e.GetCurrentPoint(owner).Properties.IsLeftButtonPressed ||
                source.FindAncestorOfType<CheckBox>(true) is not null ||
                source.FindAncestorOfType<ListBoxItem>(true)?.DataContext is not FileEntry { IsParent: false } row ||
                source.FindAncestorOfType<FilePanel>(true) is not { } panel || panel.Recursive || panel.HiddenMarks) return;
            var other = panel == left ? right : left;
            if (other.Recursive || other.Folder is null || FileHistory.Same(panel.Folder, other.Folder)) return;
            pending = new Drag(e.Pointer, e.GetPosition(owner), panel, other, row, panel.Folder, other.Folder);
        }, RoutingStrategies.Tunnel);
        owner.AddHandler(InputElement.PointerMovedEvent, Move, RoutingStrategies.Tunnel, handledEventsToo: true);
        owner.AddHandler(InputElement.PointerReleasedEvent, Release, RoutingStrategies.Tunnel, handledEventsToo: true);
        owner.PointerCaptureLost += (_, e) =>
        {
            if (e.Pointer == pending?.Pointer && e.Pointer.Captured != owner && dragging) Cancel();
        };
        owner.DetachedFromVisualTree += (_, _) => Cancel();
    }

    internal bool Cancel()
    {
        var old = pending;
        pending = null;
        if (!dragging) return false;
        dragging = false;
        if (old?.Pointer.Captured == owner) old.Pointer.Capture(null);
        hint("");
        return true;
    }

    private void Move(object? sender, PointerEventArgs e)
    {
        if (pending is not { } item || e.Pointer != item.Pointer) return;
        if (!e.GetCurrentPoint(owner).Properties.IsLeftButtonPressed || !enabled()) { Cancel(); return; }
        if (!dragging)
        {
            var delta = e.GetPosition(owner) - item.Start;
            if (delta.X * delta.X + delta.Y * delta.Y < 36) return;
            if (item.Source.Current != item.Row || item.Source.HasMarks && !item.Source.Selection().Contains(item.Row.Path))
            {
                Cancel();
                return;
            }
            e.Pointer.Capture(owner);
            dragging = true;
        }
        var verb = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? "Move" : "Copy";
        hint($"{verb} to {item.Destination} · Shift moves · Esc cancels");
        e.Handled = true;
    }

    private void Release(object? sender, PointerReleasedEventArgs e)
    {
        if (pending is not { } item || e.Pointer != item.Pointer || !Cancel()) return;
        e.Handled = true;
        if (!enabled() || item.Source.Current != item.Row || item.Source.Folder != item.Folder ||
            item.Target.Folder != item.Destination || item.Source.HiddenMarks ||
            !new Rect(item.Target.Bounds.Size).Contains(e.GetPosition(item.Target))) return;
        transfer(e.KeyModifiers.HasFlag(KeyModifiers.Shift));
    }
}
