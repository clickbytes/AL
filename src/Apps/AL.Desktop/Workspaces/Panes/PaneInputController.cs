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
        header.PointerCaptureLost += (_, e) =>
        {
            if (drag is { } current && current.Pointer == e.Pointer && current.Header == header)
                drag = null;
        };
        header.PointerReleased += (_, e) =>
        {
            if (drag is not { } current || current.Pointer != e.Pointer || current.Header != header) return;
            var position = e.GetPosition(root);
            CancelDrag();
            if (Math.Abs(position.X - current.Origin.X) + Math.Abs(position.Y - current.Origin.Y) < 6 ||
                state.DisplayedScreen != current.Screen || state.ActiveLayout != current.Layout ||
                getId() != current.Layout.ActivePaneId || resolveHeader(current.Layout.ActivePaneId) != header) return;
            foreach (var leaf in current.Layout.Panes)
            {
                if (leaf.PaneId == current.Layout.ActivePaneId ||
                    resolveHeader(leaf.PaneId) is not { IsEffectivelyVisible: true } target ||
                    !new Rect(target.Bounds.Size).Contains(e.GetPosition(target))) continue;
                if (current.Layout.TrySwap(current.Layout.ActivePaneId, leaf.PaneId, out var changed))
                    render(changed);
                break;
            }
        };
    }

    internal bool CancelDrag()
    {
        if (drag is not { } current) return false;
        drag = null;
        if (ReferenceEquals(current.Pointer.Captured, current.Header)) current.Pointer.Capture(null);
        return true;
    }

    internal bool MoveFocus(KeyEventArgs e)
    {
        if (state.ActiveLayout is not { } layout || ShortcutNeighbor(layout, e) is not { } next) return false;
        focus(next.PaneId);
        return true;
    }

    internal static WorkspacePane? ShortcutNeighbor(WorkspaceLayout layout, KeyEventArgs e)
    {
        if (e.KeyModifiers != (KeyModifiers.Control | KeyModifiers.Alt)) return null;
        PaneDirection? direction = e.Key switch
        {
            Key.Left => PaneDirection.Left,
            Key.Right => PaneDirection.Right,
            Key.Up => PaneDirection.Up,
            Key.Down => PaneDirection.Down,
            _ => null
        };
        return direction is { } target ? layout.DirectionalNeighbor(layout.ActivePaneId, target) : null;
    }
}
