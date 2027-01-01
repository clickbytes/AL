namespace AL.Desktop;

internal static class CommandOrder
{
    internal static ICommandSource[] Sources(
        AssistantCommandSource assistant, AppCommandSource app, WindowCommandSource window,
        ScreenCommandSource screen, PaneCommandSource pane, TerminalCommandSource terminalCommands,
        SessionsCommandSource sessions, SettingsCommandSource settingsCommands, DockCommandSource dock,
        Func<CommandContext, IEnumerable<WorkspaceCommand>> places,
        Func<CommandContext, IEnumerable<WorkspaceCommand>> connections,
        Func<CommandContext, IEnumerable<WorkspaceCommand>> tools,
        Func<CommandContext, IEnumerable<WorkspaceCommand>> waiting,
        Func<CommandContext, IEnumerable<WorkspaceCommand>> projects)
    {
        return
        [
            assistant,
            Group("app.pages", app.Pages),
            Group("window.close", window.Close),
            Group("window.places", places),
            Group("connections", connections),
            Group("terminal.text", terminalCommands.Text),
            Group("tools", tools),
            Group("agents.waiting", waiting),
            Group("screen.new", screen.New),
            Group("sessions.catalog", sessions.Catalog),
            Group("window.sessionTabs", window.SessionTabs),
            Group("screen.selected", screen.Selected),
            Group("screen.close", screen.Close),
            Group("pane.background", pane.Background),
            Group("screen.reopen", screen.Reopen),
            Group("sessions.new", sessions.New),
            Group("sessions.contributed", sessions.Contributed),
            Group("sessions.accounts", sessions.Accounts),
            Group("screen.arrangement", screen.Arrangement),
            Group("window.surroundings", window.Surroundings),
            Group("settings.theme", settingsCommands.Theme),
            Group("settings.fields", settingsCommands.Fields),
            Group("projects", projects),
            Group("app.resources", app.Resources),
            Group("app.details", app.Details),
            dock,
            Group("pane.layout", pane.Layout),
            Group("app.console", app.Console),
            Group("settings.shortcuts", settingsCommands.Shortcuts),
            Group("sessions.recovery", sessions.Recovery),
            Group("terminal.archives", terminalCommands.Archives),
            Group("sessions.layouts", sessions.Layouts),
            Group("window.new", window.NewWindow),
            Group("terminal.textSize", terminalCommands.TextSize),
            Group("app.logs", app.Logs),
            Group("app.notices", app.Notices),
            Group("terminal.fontSizes", terminalCommands.FontSizes),
            Group("app.extensions", app.Extensions),
            Group("app.reconnect", app.Reconnect),
            Group("terminal.background", terminalCommands.EndInBackground),
            Group("settings.launch", settingsCommands.Launch),
            Group("terminal.control", terminalCommands.Control),
            Group("pane.close", pane.Close),
            Group("terminal.running", terminalCommands.Running),
            Group("terminal.end", terminalCommands.End)
        ];

        static DelegatedCommands Group(string name, Func<CommandContext, IEnumerable<WorkspaceCommand>> commands) =>
            new(name, commands);
    }
}
