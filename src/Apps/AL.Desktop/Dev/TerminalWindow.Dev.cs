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

    // Terminals of the screen on display, focused one included. A screen without a pane layout has one terminal.
    internal IReadOnlyList<DevTerminal> DevScreenTerminals()
    {
        var focusedPane = ActivePane;
        if (ActiveLayout is not { } layout) return [PrimaryDevTerminal(true)];
        return layout.Panes.Select(pane => panes.TryGetValue(pane.PaneId, out var view)
            ? PaneDevTerminal(view, ReferenceEquals(view, focusedPane))
            : PrimaryDevTerminal(focusedPane is null)).ToArray();
    }

    internal DevTerminal DevFocusedTerminal()
    {
        var terminals = DevScreenTerminals();
        return terminals.FirstOrDefault(item => item.IsFocused) ?? (terminals.Count > 0 ? terminals[0] : PrimaryDevTerminal(true));
    }

    private DevTerminal PrimaryDevTerminal(bool focused) =>
        new(PrimaryViewId ?? Guid.Empty, controller, terminal, primaryFooter, () => DevHistory(controller, null), focused);

    private DevTerminal PaneDevTerminal(WorkspacePaneView view, bool focused) =>
        new(view.PaneId, view.Controller, view.Terminal, view.Footer, () => DevHistory(view.Controller, view.PaneId), focused);

    private IReadOnlyList<TerminalResourceSample> DevHistory(SessionController owner, Guid? pane) =>
        tabCpu.History(ScreenCpuTarget(owner.Current?.Id, pane).Key);
}
