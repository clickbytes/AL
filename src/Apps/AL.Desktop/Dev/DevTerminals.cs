namespace AL.Desktop;

/// <summary>Captures the terminal, pane and host identities selected by a developer command.</summary>
internal sealed class DevTerminals(IPanes panes, SessionController host, TerminalView empty, TabCpuSampler samples,
    IWindowLife life)
{
    internal IReadOnlyList<DevTerminal> Screen()
    {
        if (panes.ActiveLayout is not { } layout) return [Empty()];
        var focused = panes.ActivePane;
        return layout.Panes.Select(leaf => panes.Views[leaf.PaneId])
            .Select(view => Capture(view, ReferenceEquals(view, focused))).ToArray();
    }

    internal DevTerminal Focused()
    {
        var screen = Screen();
        return screen.FirstOrDefault(item => item.IsFocused) ?? screen.FirstOrDefault() ?? Empty();
    }

    private DevTerminal Empty() => new(Guid.Empty, host, empty, new PaneFooter(), () => [], true,
        () => !life.Ending && panes.ActiveLayout is null);

    private DevTerminal Capture(Pane view, bool focused)
    {
        var pane = view.PaneId;
        var owner = view.Controller;
        var generation = owner.Generation;
        var session = owner.Current?.Id;
        return new(pane, owner, view.Terminal, view.Footer,
            () => samples.History(TabCpuMonitor.Target(panes, session, pane).Key), focused,
            () => !life.Ending && owner.Generation == generation && owner.Current?.Id == session &&
                panes.Views.GetValueOrDefault(pane) == view);
    }
}
