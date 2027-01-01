namespace AL.Desktop;

/// <summary>A pane or screen can disappear while the person is editing its name.</summary>
internal sealed class ExplorerNodeName(IOpenWindow owner, ExplorerLabels labels, IDialogs dialogs,
    ILayoutSaver layout, IRedraw redraw)
{
    internal static bool Exists(IOpenWindow owner, Guid screen, Guid? pane) =>
        !owner.Phases.IsClosing && !owner.Phases.IsRearranging && !owner.Phases.IsRestoringLayout &&
        owner.Screens.FindView(screen) is not null &&
        (pane is null || owner.Panes.Layouts.GetValueOrDefault(screen)?.Panes.Any(p => p.PaneId == pane) == true);

    internal async Task RenameAsync(Guid screen, Guid? pane, Action refreshPaneNames, Action refreshInputTarget)
    {
        if (!Exists(owner, screen, pane)) return;
        var title = pane is null ? "Rename screen" : "Rename pane";
        string? value;
        if (pane is null)
        {
            var accepted = await WorkspaceSnapshotDialog.NameWithMarkerAsync(dialogs, title, "Display name", "Rename",
                labels.ScreenNames.Find(screen), labels.Markers.MarkerId(screen));
            if (accepted is null || !Exists(owner, screen, pane)) return;
            value = accepted.Value.Name;
            labels.Markers.SetMarkerId(screen, accepted.Value.MarkerId);
        }
        else
        {
            value = await WorkspaceSnapshotDialog.NameAsync(dialogs, title, "Display name", "Rename",
                labels.Identities.Names.GetValueOrDefault(pane.Value));
            if (value is null || !Exists(owner, screen, pane)) return;
        }
        if (pane is Guid paneId)
        {
            labels.Identities.Names[paneId] = value;
            if (owner.Panes.Views.TryGetValue(paneId, out var view)) view.SetDisplayName(value);
        }
        else labels.ScreenNames.Set(screen, value);
        refreshPaneNames();
        layout.Changed();
        redraw.Sessions();
        refreshInputTarget();
    }
}
