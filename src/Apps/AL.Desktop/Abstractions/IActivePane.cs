namespace AL.Desktop;

/// <summary>The pane that the person works in, for code that is not the window.</summary>
internal interface IActivePane
{
    SessionController Controller { get; }
    TerminalView Terminal { get; }

    /// <summary>
    /// Remembers what the window shows now. The result says whether it still shows that and can run a command, which
    /// work that took time asks before it acts.
    /// </summary>
    Func<bool> Capture();
}
