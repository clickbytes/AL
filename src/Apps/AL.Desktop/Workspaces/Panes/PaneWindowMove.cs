using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed record PaneDestinationWindow(INewWindow Window, IScreenOpener Opener, PaneIdentities Identities,
    ILayoutSaver Layout);

/// <summary>Moves one live pane across window connections. Only the destination created for this move can roll back.</summary>
internal sealed class PaneWindowMove(IOpenWindow owner, PaneIdentities identities, WindowNavigationState navigation,
    INotices notices, ILayoutSaver save, PaneLifecycle lifecycle, Func<Guid, Task> closeScreen,
    Func<PaneDestinationWindow> createDestination, Action rememberMovedLayout)
{
    private sealed record Attachment(Pane View, Func<Task> Discard);

    /// <summary>Opens another window with a pane of its own for the terminal, or leaves none behind.</summary>
    private async Task<Attachment?> OpenPaneDestinationAsync(Guid paneId, SessionInfo session, Guid generation,
        int? fontSize, Func<bool> sourceCurrent)
    {
        var target = createDestination();
        Pane? moved = null;
        var opened = false;
        bool Attached() => moved?.Controller.Current is { Exited: false } live && live.Id == session.Id;
        try
        {
            await target.Window.Host.StartAsync();
            if (!sourceCurrent() || !target.Window.Host.Connected || target.Window.Host.Generation != generation) return null;
            await target.Opener.OpenAsync(PaneStart.Existing(session), installed: pane =>
            {
                moved = pane;
                identities.Copy(paneId, session.Id, target.Identities, pane.PaneId);
                if (fontSize is int size) pane.SetFontSize(size, isOverride: true);
            });
            if (!sourceCurrent() || target.Window.Phases.IsClosing || !Attached() ||
                WorkspaceWindowLimit.Refusal(owner.Workspace) is not null) return null;
            target.Layout.Changed();
            target.Window.Show();
            opened = !target.Window.Phases.IsClosing && sourceCurrent() && Attached();
            return opened ? new Attachment(moved!, target.Window.DiscardAsync) : null;
        }
        finally
        {
            if (!opened)
            {
                await target.Window.DiscardAsync();
                if (sourceCurrent())
                    notices.Post(WorkspaceWindowLimit.Refusal(owner.Workspace) ?? "The destination could not show the terminal.", NoticeSeverity.Warning);
            }
        }
    }

    private bool RefuseAnotherWindow()
    {
        if (WorkspaceWindowLimit.Refusal(owner.Workspace) is not { } refusal) return false;
        notices.Post(refusal, NoticeSeverity.Warning);
        return true;
    }

    // The other window attaches first, so a move that fails leaves this one as it was.
    internal async Task MovePaneToNewWindowAsync(Pane view)
    {
        var id = view.PaneId;
        if (owner.Phases.IsClosing || owner.Phases.IsChangingLayout || owner.Host.Busy || owner.Panes.DisplayedScreen is not Guid source ||
            owner.Panes.ActiveLayout is not { } layout || owner.Panes.Views.GetValueOrDefault(id) != view ||
            view.Controller.Current is not { Exited: false } session || RefuseAnotherWindow()) return;
        var generation = view.Controller.Generation;
        var writer = view.Controller.ActiveWriter;
        var revision = navigation.Revision;
        bool SourceCurrent() => !owner.Phases.IsClosing && owner.Panes.DisplayedScreen == source && navigation.Revision == revision &&
            owner.Panes.Layouts.GetValueOrDefault(source) == layout && owner.Panes.Views.GetValueOrDefault(id) == view &&
            view.Controller.Generation == generation && view.Controller.ActiveWriter == writer &&
            view.Controller.Current is { Exited: false } live && live.Id == session.Id && live.Epoch == session.Epoch;

        using var moving = owner.Phases.Enter(WindowPhase.Moving, notices.Refuse);
        if (moving is null) return;
        if (await OpenPaneDestinationAsync(id, session, generation, view.FontSizeOverride, SourceCurrent)
            is not { } moved) return;
        // Leaving the terminal gives up the right to write, which the pane in the other window then takes.
        if (!await PaneDeparture.LeaveAsync(view, session.Id, moved.Discard, notices.Refuse)) return;
        if (owner.Phases.IsClosing || owner.Panes.Views.GetValueOrDefault(id) != view) return;
        if (owner.Panes.Layouts.GetValueOrDefault(source) is { Panes.Count: 1 }) await closeScreen(source);
        else await lifecycle.RemovePaneAsync(id, source);
        if (writer is not null) await moved.View.Controller.ClaimIfFreeAsync();
        save.Changed();
        rememberMovedLayout();
        moved.View.FocusTerminal();
    }
}
