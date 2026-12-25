using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>A terminal that this controller was attached to and that has ended.</summary>
/// <param name="End">None when the host no longer remembers it or could not be asked.</param>
internal sealed record EndedTerminal(SessionInfo Session, Guid Generation, SessionEnd? End, TerminalFrame? Seen)
{
    /// <summary>The newest screen that is still known.</summary>
    internal TerminalFrame? Last => End?.Frame ?? Seen;
}
