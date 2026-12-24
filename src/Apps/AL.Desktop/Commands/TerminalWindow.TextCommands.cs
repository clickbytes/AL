namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private IEnumerable<WorkspaceCommand> TerminalTextCommands()
    {
        if (tools.IsVisible) yield break;
        var terminalView = ActiveTerminal;
        var target = CaptureCommandTarget(ActiveViewId);
        var session = ActiveController.Current;
        var label = session is null ? "" : $"{ShellName(session.Shell)} · PID {session.ProcessId}";
        var unavailable = terminalView.SearchFrame is null ? "No terminal output" : null;

        WorkspaceCommand Action(string id, string title, string shortcut, string aliases,
            Func<Task> run, string? reason = null) =>
            new(title, shortcut, () =>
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

        yield return Action("terminal.find", "Find in terminal", "Ctrl+Shift+F", "search text history", () =>
        {
            search.Open(terminalView, label.Length == 0 ? "Terminal" : label);
            return Task.CompletedTask;
        });
        yield return Action("terminal.copy", "Copy selection", "Ctrl+Shift+C", "clipboard text",
            terminalView.CopySelectionAsync, terminalView.HasSelection ? null : "No selection");
        yield return Action("terminal.paste", "Paste", "Ctrl+Shift+V", "clipboard insert",
            terminalView.RequestPasteAsync, !ActiveController.Connected ? "Host disconnected" :
            ActiveController.Busy || controller.Busy ? "Terminal busy" :
            target.Writer is null || !terminalView.CanWrite ? "Read-only view" : null);
        yield return Action("terminal.selectAll", "Select all loaded text", "", "select history output", () =>
        {
            terminalView.SelectLoadedText();
            return Task.CompletedTask;
        });
        yield return Action("terminal.prompt.previous", "Previous prompt", "Ctrl+Shift+Up", "jump shell marker",
            () => terminalView.JumpToPromptAsync(previous: true));
        yield return Action("terminal.prompt.next", "Next prompt", "Ctrl+Shift+Down", "jump shell marker",
            () => terminalView.JumpToPromptAsync(previous: false));
        yield return Action("terminal.bottom", "Scroll to bottom", "", "end latest output follow", () =>
        {
            terminalView.ScrollToBottom();
            return Task.CompletedTask;
        }, terminalView.IsScrolledBack ? null : "Already at the bottom");
    }
}
