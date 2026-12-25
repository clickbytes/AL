namespace AL.Desktop;

/// <summary>Why a command cannot run in a window as it is now.</summary>
internal readonly record struct CommandAvailability(bool HasTerminal, bool ToolPage, bool Offline, bool IsBusy)
{
    internal const string NoTerminal = "No terminal in this window";
    internal const string ReturnToTerminal = "Return to the terminal first";
    internal const string HostOffline = "Session host offline";
    internal const string Busy = "Busy, try again";
    internal const string SplitFirst = "Split this screen first";
    internal const string OnlyOnePane = "Only one pane";
    internal const string OnlyOneScreen = "Only one screen";
    internal const string NoSelection = "No selection";
    internal const string ReadOnly = "Read-only";
    internal const string Outdated = "Nothing was run: the window changed while the command palette was open. Try again.";
    internal const string NoProject = "No project for this session";

    /// <summary>For a command that changes the screen or the pane that is shown.</summary>
    internal string? Screen => !HasTerminal ? NoTerminal : ToolPage ? ReturnToTerminal : null;

    /// <summary>For a command that needs the session host.</summary>
    internal string? Host => Offline ? HostOffline : IsBusy ? Busy : null;

    /// <summary>For a command that needs both.</summary>
    internal string? Terminal => Screen ?? Host;
}
