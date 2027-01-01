namespace AL.Desktop;

internal sealed record InspectedPane(Guid Pane, Guid Generation, Guid Session, long Started, string? Context);

/// <summary>Resolves the chosen row, pinned terminal or active pane for the next sample and limit write.</summary>
internal sealed class ResourceFocus(SessionController controller, IActivePane active, IPanes panes, IWindowLife life,
    WindowNavigationState navigation)
{
    internal Guid? Row { get; set; }
    internal InspectedPane? Inspected { get; private set; }
    internal bool Pinned { get; private set; }
    internal bool Flyout { get; private set; }

    internal void Inspect(InspectedPane pane)
    {
        Inspected = pane;
        Pinned = false;
        Flyout = true;
    }

    internal void Pin() => Pinned = Inspected is not null;

    internal void Unpin()
    {
        Pinned = false;
        Inspected = null;
    }

    internal void Hide()
    {
        Flyout = false;
        if (!Pinned) Inspected = null;
    }

    // The pane or window connection that holds a terminal, when this window has one.
    internal SessionController? Holder(Guid session) =>
        panes.Views.Values.Select(view => view.Controller).Prepend(controller).FirstOrDefault(owner =>
            owner.Generation == controller.Generation && owner.Current?.Id == session);

    internal ResourceSelection Select(bool page, bool details)
    {
        if (life.Ending) return default;
        if (page)
        {
            var chosen = Row ?? Guid.Empty;
            var holder = Holder(chosen);
            var source = holder ?? controller;
            return new(source, new(source.Generation, null, chosen, holder?.Current?.Epoch ?? 0, false,
                holder?.ActiveWriter, navigation.Revision), false, true);
        }
        if (Inspected is { } pinned && (Flyout || Pinned && details))
        {
            var inspected = panes.Views.GetValueOrDefault(pinned.Pane)?.Controller;
            if (inspected?.Generation == pinned.Generation && inspected.Current is { } current && current.Id == pinned.Session && current.StartedUtcTicks == pinned.Started)
            {
                return new(inspected, new(pinned.Generation, pinned.Pane, pinned.Session, current.Epoch,
                    current.Exited, inspected.ActiveWriter, navigation.Revision), true, false);
            }
            return new(controller, new(pinned.Generation, pinned.Pane, pinned.Session, 0, true, null,
                navigation.Revision), true, false);
        }
        var owner = active.Controller;
        var target = new ResourceTarget(owner.Generation, panes.ActiveLayout?.ActivePaneId, owner.Current?.Id ?? Guid.Empty,
            owner.Current?.Epoch ?? 0, owner.Current?.Exited == true, owner.ActiveWriter, navigation.Revision);
        return new(owner, target, details, false);
    }
}
