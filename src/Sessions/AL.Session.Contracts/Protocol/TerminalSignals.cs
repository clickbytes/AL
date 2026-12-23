namespace AL.Session.Contracts;

/// <summary>What a program says about itself (OSC 7501). Any program can send it, so it is only ever displayed.</summary>
public enum ProgramState { Idle, Working, Blocked, Done, Error }

public enum ProgramBlock { Permission, Question, Auth }

/// <summary>
/// The most urgent state that the programs of one terminal report. <paramref name="App"/> is a short name of ASCII
/// letters, digits, '.', '_' and '-', or null. No other reported text leaves the host.
/// </summary>
public sealed record ProgramReport(ProgramState State, ProgramBlock? Block, int? Progress, string? App, long ChangedUtcTicks);

/// <summary>A terminal without a report is not listed. That means unknown, never idle.</summary>
public sealed record SessionProgram(Guid SessionId, ProgramReport Report);

public enum TerminalMouse { None, Buttons, Drag, Motion }

/// <param name="Keyboard">The flags of the kitty keyboard protocol that the program has set.</param>
/// <param name="WindowsKeys">The console accepts whole Windows key events (DECSET 9001). ConPTY asks for them.</param>
public sealed record TerminalInputModes(int Keyboard, TerminalMouse Mouse, bool SgrMouse, bool WindowsKeys = false)
{
    public static TerminalInputModes Default { get; } = new(0, TerminalMouse.None, false);
}

/// <summary>A link on the visible screen. The address is what the program sent and is not checked.</summary>
public sealed record TerminalLink(int Row, int Column, int Width, string Address);

/// <summary>What a screen needs besides its frame. Kept apart from TerminalFrame for older clients.</summary>
public sealed record TerminalSignals(TerminalInputModes Input, TerminalLink[]? Links = null)
{
    public static TerminalSignals None { get; } = new(TerminalInputModes.Default);
}
