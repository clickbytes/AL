using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Opens screens for new terminals and for terminals that no pane shows.</summary>
internal interface IScreenOpener
{
    /// <summary>Why no terminal can start now, or null when one can.</summary>
    string? Blocker { get; }

    /// <summary>The size that a program of a new screen starts with.</summary>
    (int Columns, int Rows) StartingGrid { get; }

    /// <summary>Opens a screen with a shell, the default one without a name.</summary>
    /// <returns>The terminal, or null after the reason was said.</returns>
    Task<SessionInfo?> OpenShellAsync(string? shell, string? folder);

    /// <summary>Opens a screen with one pane for the terminal that the start gives.</summary>
    /// <param name="installed">Runs before the new pane is drawn.</param>
    /// <param name="notStarted">Takes what the host said when no terminal was started.</param>
    Task<SessionInfo?> OpenAsync(PaneStart start, Action<Pane>? installed = null, Action<string>? notStarted = null);
}
