namespace AL.Desktop;

// Developer mode: the hidden command group and the adapter that gives dev tools their terminals.
// Each tool area lives in its own partial (TerminalWindow.DevStress.cs, DevBench.cs, DevTools.cs, DevChaos.cs).
internal sealed partial class TerminalWindow
{
    private readonly DevMode dev = DevMode.FromEnvironment();

    private IEnumerable<WorkspaceCommand> DevCommands()
    {
        if (!dev.Enabled)
        {
            // Visible only when the palette query is exactly one of the cheat codes.
            yield return new("Enable developer mode", "", () =>
            {
                dev.Enable();
                Notify("Developer mode on. Search \"dev\" in the command palette.", NoticeSeverity.Information);
                return Task.CompletedTask;
            }, "", PaletteCategory.Dev, Id: "dev.enable", Secret: DevMode.Codes);
            yield break;
        }

        yield return new("Dev · Disable developer mode", "", () =>
        {
            dev.Disable();
            Notify("Developer mode off.", NoticeSeverity.Information);
            return Task.CompletedTask;
        }, "developer cheat", PaletteCategory.Dev, Id: "dev.disable");
        foreach (var command in DevStressCommands()) yield return command;
        foreach (var command in DevBenchCommands()) yield return command;
        foreach (var command in DevToolCommands()) yield return command;
        foreach (var command in DevChaosCommands()) yield return command;
    }

    // Terminals of the screen on display, focused one included. Without a screen there is one that shows nothing.
    internal IReadOnlyList<DevTerminal> DevScreenTerminals()
    {
        var focusedPane = ActivePane;
        if (ActiveLayout is not { } layout) return [NoDevTerminal()];
        return layout.Panes.Select(pane => panes[pane.PaneId])
            .Select(view => PaneDevTerminal(view, ReferenceEquals(view, focusedPane))).ToArray();
    }

    internal DevTerminal DevFocusedTerminal()
    {
        var terminals = DevScreenTerminals();
        return terminals.FirstOrDefault(item => item.IsFocused) ?? (terminals.Count > 0 ? terminals[0] : NoDevTerminal());
    }

    // The tools report into a footer that is never shown while no pane is active.
    private DevTerminal NoDevTerminal() => new(Guid.Empty, controller, noTerminal, new PaneFooter(), () => [], true);

    private DevTerminal PaneDevTerminal(Pane view, bool focused) =>
        new(view.PaneId, view.Controller, view.Terminal, view.Footer, () => DevHistory(view.Controller, view.PaneId), focused);

    private IReadOnlyList<TerminalResourceSample> DevHistory(SessionController owner, Guid? pane) =>
        tabCpu.History(ScreenCpuTarget(owner.Current?.Id, pane).Key);
}
