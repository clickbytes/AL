using AL.Session.Contracts;
using Avalonia;
using Avalonia.Input;

namespace AL.Desktop;

/// <summary>A web address or a path under the pointer, as the view shows it while Ctrl is down.</summary>
internal sealed record LinkHover(CellSelection Cells, string Target, bool Web)
{
    /// <summary>The text of the box that names the destination.</summary>
    internal string Label => Web ? TerminalLinkHover.Shorten(Target) :
        "Ctrl+click  ·  " + (Target.Length <= 180 ? Target : "…" + Target[^180..]);
}

/// <summary>
/// The links and locations under the pointer. Ctrl shows a destination. Only an explicit action may touch the disk or
/// a web browser.
/// </summary>
/// <param name="focus">A click on a link focuses the pane.</param>
/// <param name="confirm">Asks before an address that the link text does not show. False when it cannot ask.</param>
internal sealed class TerminalLinkHover(TerminalSurface surface, TerminalScrollback scrollback, PaneFeedback feedback,
    Action focus, Func<string, Task<bool>> confirm, Action<LinkHover?> changed)
{
    private sealed record PointerRow(
        TerminalFrame Frame, TerminalLink[]? Links, int Row, IReadOnlyList<LocationHit> Hits);

    private Point? pointer;
    private bool key;
    private PointerRow? pointerRow;
    // The link or location under the last right click, and where that click was, for the context menu.
    private LocationHit? contextHit;
    private Point? contextPoint;

    internal LinkHover? Hover { get; private set; }
    internal Func<TerminalLocation, Task>? OpenPath { get; set; }
    internal Action<string> OpenTarget { get; set; } = LinkLauncher.Open;
    internal LinkHit? ContextLink => contextHit?.Link;

    internal LocationHit? TakeContextHit()
    {
        var hit = contextHit;
        contextHit = null;
        return hit;
    }

    internal void ForgetContextHit() => contextHit = null;

    /// <summary>A button went down. Keeps what is under a right click, and opens what is under a Ctrl+click.</summary>
    /// <returns>True when the press was a click on a link.</returns>
    internal bool Press(PointerUpdateKind update, bool right, Point position, KeyModifiers modifiers)
    {
        contextHit = right ? LocationAt(position) : null;
        contextPoint = right ? position : null;
        if (ClickTarget(update, position, modifiers) is not { } hit) return false;
        focus();
        Open(hit);
        return true;
    }

    /// <summary>Where a command takes its text: the last right click for a menu, else the pointer.</summary>
    internal Point? ContextPoint(bool fromMenu)
    {
        var point = fromMenu ? contextPoint : pointer;
        if (fromMenu) contextPoint = null;
        return point;
    }

    // OSC 8 metadata describes the live frame only. Older rows still have their printed text.
    internal TerminalLink[]? ProgramLinks => surface.Frame is { } frame && scrollback.Source is { } source &&
        source.Frame?.Offset == frame.Offset ? source.Signals.Links : null;

    internal IReadOnlyList<LocationHit> Visible() => surface.Frame is { } frame
        ? TerminalLocations.Visible(frame, ProgramLinks, scrollback.Offset) : [];

    internal LocationHit? Hovered() => pointer is { } at ? LocationAt(at) : null;

    private LocationHit? LocationAt(Point position)
    {
        if (!surface.OnGrid(position)) return null;
        var frame = surface.Frame!;
        var cell = surface.Cell(position, scrollback.Offset);
        var links = ProgramLinks;
        if (!key) return TerminalLocations.Find(frame, links, cell);
        // Pointer moves across the same row are frequent. Never retain a separate index of the history.
        if (pointerRow is not { } cached || !ReferenceEquals(cached.Frame, frame) ||
            cached.Links != links || cached.Row != cell.Row)
            pointerRow = new(frame, links, cell.Row, TerminalLocations.OnRow(frame, links, cell.Row));
        foreach (var hit in pointerRow.Hits)
            if (hit.Cells.Contains(cell)) return hit;
        return null;
    }

    internal void Track(Point? position, bool control)
    {
        pointer = position;
        key = control;
        Refresh();
    }

    /// <summary>Ctrl went down or up while the pointer rests.</summary>
    internal void Hold(bool control) => Track(pointer, control);

    internal void Refresh()
    {
        if (!key || surface.Frame is not { } frame || !ReferenceEquals(pointerRow?.Frame, frame)) pointerRow = null;
        var hit = key && pointer is { } position ? LocationAt(position) : null;
        var next = hit switch
        {
            { Link: { } link } when Decide(link) is { } decision => new LinkHover(hit.Cells, decision.Target, true),
            { Location: { } path } when OpenPath is not null => new LinkHover(hit.Cells, path.Display, false),
            _ => null
        };
        if (next == Hover) return;
        Hover = next;
        changed(next);
    }

    // What a Ctrl+click opens, or null when the press means something else.
    private LocationHit? ClickTarget(PointerUpdateKind update, Point position, KeyModifiers modifiers)
    {
        if (update != PointerUpdateKind.LeftButtonPressed || !modifiers.HasFlag(KeyModifiers.Control) ||
            modifiers.HasFlag(KeyModifiers.Alt) || LocationAt(position) is not { } hit) return null;
        return hit.Location is not null && OpenPath is null ? null : hit;
    }

    private void Open(LocationHit hit)
    {
        if (hit.Link is { } link) _ = OpenAsync(link);
        else if (hit.Location is { } path && OpenPath is { } open)
            _ = UiCommand.RunAsync(() => open(path), "Open location");
    }

    internal async Task OpenAsync(LinkHit link)
    {
        var operation = feedback.Begin();
        if (Decide(link) is not { } decision)
        {
            feedback.Complete(operation, "LINK NOT OPENED · WEB ADDRESSES ONLY", failed: true);
            return;
        }
        try
        {
            if (decision.Confirm && !await confirm(decision.Target)) return;
            OpenTarget(decision.Target);
        }
        catch (Exception)
        {
            feedback.Complete(operation, "LINK NOT OPENED", failed: true);
        }
    }

    internal static LinkDecision? Decide(LinkHit link) =>
        LinkPolicy.Check(link.Address, link.FromProgram ? link.Text : null);

    // The host is always shown whole, because it says where the link leads.
    internal static string Shorten(string target)
    {
        const int pathLimit = 160;
        var path = target.IndexOfAny(['/', '?', '#'], target.IndexOf("://", StringComparison.Ordinal) + 3);
        return path < 0 || target.Length - path <= pathLimit ? target : target[..(path + pathLimit)] + "…";
    }
}
