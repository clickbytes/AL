using AL.Commands;

namespace AL.Desktop;

internal static class WorkspaceActionIds
{
    internal const string CommandConsole = "commands.console";
    internal const string CommandPalette = "commands.palette";
    internal const string Home = "app.home";
    internal const string Settings = "app.settings";
    internal const string Explorer = "view.explorer";
    internal const string Details = "view.details";
    internal const string FocusDock = "dock.focus";
    internal const string AskAssistant = "assistant.ask";
    internal const string SpeechToTextTool = "dictate"; // Part of the saved shortcut key.
    internal const string SpeechToText = "tools." + SpeechToTextTool;
    internal const string FullScreen = "view.fullscreen";
    internal const string NewScreen = "screen.new";
    internal const string ScreenSelect = "screen.select";
    internal const string NewSession = "session.new";
    internal const string PaneSplitRight = "pane.split.right";
    internal const string PaneSplitDown = "pane.split.down";
    internal const string PaneClose = "pane.close";
    internal const string PaneFocus = "pane.focus.direction";
    internal const string PaneCycle = "pane.focus.cycle";
    internal const string PaneResize = "pane.resize.direction";
    internal const string PaneZoom = "pane.zoom";
    internal const string PaneEqualize = "pane.equalize";
    internal const string TextSize = "terminal.text-size";
    internal const string ScrollBottom = "terminal.bottom";
    internal const string Find = "terminal.find";
    internal const string Copy = "terminal.copy";
    internal const string Paste = "terminal.paste";
    internal const string PreviousPrompt = "terminal.prompt.previous";
    internal const string NextPrompt = "terminal.prompt.next";
    internal const string AgentNextWaiting = "agent.waiting.next";
    internal const string AgentHistory = "agents.history";
    internal const string Files = "files.open";
    internal const string MoveToBackground = "pane.background";
    internal const string EndTerminal = "terminal.end";

    /// <summary>The palette command that does what an action of the AL console does, or null.</summary>
    internal static string? CommandOf(string capability) => capability switch
    {
        CapabilityRegistry.NewSession => NewScreen,
        CapabilityRegistry.DetachSession => MoveToBackground,
        CapabilityRegistry.EndSession => EndTerminal,
        _ => null
    };
}
