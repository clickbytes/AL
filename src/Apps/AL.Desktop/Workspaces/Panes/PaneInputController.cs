using Avalonia;
using Avalonia.Input;

namespace AL.Desktop;

// Pointer capture belongs to the window. A drag belongs to the exact screen,
// layout and header that started it, even when the primary header is reused.
internal sealed class PaneInputController(Visual root, WindowPaneState state,
    Func<Guid, PaneHeader?> resolveHeader, Action<Guid> focus, Action<WorkspaceLayout> render)
{
    private sealed record Drag(IPointer Pointer, PaneHeader Header, Point Origin, Guid Screen, WorkspaceLayout Layout);
    private Drag? drag;
    private PaneHeader? targetMark;

    internal void Bind(PaneHeader header, Func<Guid?> getId)
    {
        header.PointerPressed += (_, e) =>
        {
            if (drag is not null || !e.GetCurrentPoint(header).Properties.IsLeftButtonPressed ||
                e.Source is Visual source && header.IsAction(source) ||
                getId() is not Guid id || resolveHeader(id) != header) return;

            focus(id);
            if (state.DisplayedScreen is not Guid screen || state.ActiveLayout is not { } layout ||
                layout.ActivePaneId != id || resolveHeader(id) != header || !header.IsEffectivelyVisible) return;
            drag = new(e.Pointer, header, e.GetPosition(root), screen, layout);
            e.Pointer.Capture(header);
            if (!ReferenceEquals(e.Pointer.Captured, header)) drag = null;
        };
        header.PointerMoved += (_, e) =>
        {
            if (drag is not { } current || current.Pointer != e.Pointer || current.Header != header) return;
            MarkTarget(Target(current, e, getId())?.Header);
        };
        header.PointerCaptureLost += (_, e) =>
        {
            if (drag is { } current && current.Pointer == e.Pointer && current.Header == header)
            {
                MarkTarget(null);
                drag = null;
            }
        };
        header.PointerReleased += (_, e) =>
        {
            if (drag is not { } current || current.Pointer != e.Pointer || current.Header != header) return;
            var target = Target(current, e, getId());
            CancelDrag();
            if (target is { } drop && state.ActiveLayout == current.Layout && state.DisplayedScreen == current.Screen &&
                current.Layout.TrySwap(current.Layout.ActivePaneId, drop.Id, out var changed))
                render(changed);
        };
    }

    private (Guid Id, PaneHeader Header)? Target(Drag current, PointerEventArgs pointer, Guid? id)
    {
        var position = pointer.GetPosition(root);
        if (Math.Abs(position.X - current.Origin.X) + Math.Abs(position.Y - current.Origin.Y) < 6 ||
            state.DisplayedScreen != current.Screen || state.ActiveLayout != current.Layout ||
            id != current.Layout.ActivePaneId || resolveHeader(current.Layout.ActivePaneId) != current.Header) return null;
        foreach (var leaf in current.Layout.Panes)
        {
            if (leaf.PaneId != id && resolveHeader(leaf.PaneId) is { IsEffectivelyVisible: true } target &&
                new Rect(target.Bounds.Size).Contains(pointer.GetPosition(target))) return (leaf.PaneId, target);
        }
        return null;
    }

    private void MarkTarget(PaneHeader? next)
    {
        if (targetMark == next) return;
        if (targetMark is not null) targetMark.IsSwapTarget = false;
        targetMark = next;
        if (next is not null) next.IsSwapTarget = true;
    }

    internal bool CancelDrag()
    {
        if (drag is not { } current) return false;
        drag = null;
        MarkTarget(null);
        if (ReferenceEquals(current.Pointer.Captured, current.Header)) current.Pointer.Capture(null);
        return true;
    }

}
