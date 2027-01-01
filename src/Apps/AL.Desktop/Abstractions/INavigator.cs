namespace AL.Desktop;

/// <summary>Takes the person to another place in the window.</summary>
internal interface INavigator
{
    /// <summary>Selects the pane that shows the terminal, or opens a screen for it.</summary>
    Task ShowTerminalAsync(Guid sessionId);
}
