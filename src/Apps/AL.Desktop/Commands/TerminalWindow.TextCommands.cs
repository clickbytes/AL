namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private IEnumerable<WorkspaceCommand> TerminalTextCommands()
    {
        var terminalView = ActiveTerminal;
        var target = CaptureCommandTarget(ActiveViewId);
        var session = ActiveController.Current;
        var label = session is null ? "" : $"{ShellName(session.Shell)} · PID {session.ProcessId}";
        var unavailable = tools.IsVisible ? CommandAvailability.ReturnToTerminal
            : terminalView.SearchFrame is null ? CommandAvailability.NoTerminal : null;

        WorkspaceCommand Action(string id, string title, string aliases, Func<Task> run, string? reason = null) =>
            new(title, "", () =>
            {
                if (CommandBlocker(target) is { } message)
                {
                    Notify(message, NoticeSeverity.Warning);
                    return Task.CompletedTask;
                }
                if (tools.IsVisible || ActiveTerminal != terminalView || terminalView.SearchFrame is null)
                    return Task.CompletedTask;
                return run();
            }, aliases, PaletteCategory.Terminal, label, unavailable ?? reason, id, TargetId: target.View);

        yield return Action("terminal.find", "Find in terminal", "search text history", () =>
        {
            search.Open(terminalView, label.Length == 0 ? "Terminal" : label);
            return Task.CompletedTask;
        });
        yield return Action("terminal.locations", "Find locations on screen", "links url files paths folders localhost",
            () => FindLocationsAsync(terminalView));
        yield return Action("terminal.copy", "Copy selection", "clipboard text",
            terminalView.CopySelectionAsync, terminalView.HasSelection ? null : CommandAvailability.NoSelection);
        yield return Action("terminal.paste", "Paste", "clipboard insert",
            terminalView.RequestPasteAsync, !ActiveController.Connected ? CommandAvailability.HostOffline :
            ActiveController.Busy || controller.Busy ? CommandAvailability.Busy :
            target.Writer is null || !terminalView.CanWrite ? CommandAvailability.ReadOnly : null);
        yield return Action("terminal.selectAll", "Select all text", "select loaded history output", () =>
        {
            terminalView.SelectLoadedText();
            return Task.CompletedTask;
        });
        yield return Action("terminal.prompt.previous", "Previous prompt", "jump shell marker",
            () => terminalView.JumpToPromptAsync(previous: true));
        yield return Action("terminal.prompt.next", "Next prompt", "jump shell marker",
            () => terminalView.JumpToPromptAsync(previous: false));
        yield return Action("terminal.bottom", "Scroll to bottom", "end latest output follow", () =>
        {
            terminalView.ScrollToBottom();
            return Task.CompletedTask;
        }, terminalView.IsScrolledBack ? null : "Already at the bottom");
    }
}
