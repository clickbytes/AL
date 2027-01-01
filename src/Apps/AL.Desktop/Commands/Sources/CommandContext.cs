using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>
/// What the sources ask the window for, taken once for each listing. It holds values and checks, and no window.
/// </summary>
internal sealed record CommandContext
{
    internal required CommandAvailability State { get; init; }

    /// <summary>The selected view, which the commands of a terminal act on.</summary>
    internal required Guid? View { get; init; }

    internal required Guid? Screen { get; init; }
    internal required WorkspaceLayout? Layout { get; init; }

    /// <summary>The terminal of the active pane, and its control as it was when the commands were listed.</summary>
    internal required SessionInfo? Terminal { get; init; }

    internal required SessionTarget? Writer { get; init; }
    internal required Guid SessionId { get; init; }
    internal required string SessionLabel { get; init; }
    internal required string ScreenLabel { get; init; }
    internal required string PaneLabel { get; init; }
    internal required string TerminalLabel { get; init; }
    internal required string? PreferredShell { get; init; }

    /// <summary>The host as it was: its terminals and profiles are valid for this generation only.</summary>
    internal required HostPalette Host { get; init; }

    internal required SelectionPalette Selection { get; init; }

    /// <summary>Whether the window still shows what it showed, and can run a command.</summary>
    internal required Func<bool> Current { get; init; }

    /// <summary>Why the selected target changed since the listing, or null while it is the same.</summary>
    internal required Func<string?> TargetBlocker { get; init; }

    /// <summary>For a command of the screen: also the same tree of panes, with no page over it.</summary>
    internal required Func<bool> SameScreen { get; init; }

    /// <summary>Whether the same session host is still connected.</summary>
    internal required Func<bool> SameHost { get; init; }

    internal Guid ScreenId => Screen ?? Guid.Empty;
    internal Guid PaneId => Layout?.ActivePaneId ?? Guid.Empty;

    /// <summary>The reason of a command that needs a running terminal.</summary>
    internal string? Idle => Terminal is { Exited: false } ? null : CommandAvailability.NoTerminal;
}
