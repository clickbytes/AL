using AL.Agents;
using AL.Session.Contracts;

namespace AL.Desktop;

internal enum EndedPaneAction { StartAgain, NewConversation, Reconnect, ClosePane }

/// <summary>What the bar of a pane says about its terminal, and what it offers.</summary>
/// <param name="Role">What the header of the pane says, or null.</param>
internal sealed record EndedPane(string Text, IReadOnlyList<EndedPaneAction> Actions, string? Role = "Ended");

/// <summary>Which ends close a pane, and what the others say.</summary>
internal static class EndedPaneRule
{
    internal const string Gone = "This terminal is gone";
    internal const string Restarted = "This terminal is gone: the session host was restarted";
    internal const string LostSsh = "SSH connection lost (code 255)";
    internal const string LostSshRole = "Connection ended";
    internal const string AgentRefused = "The agent ended right after it started. If you did not close it, an older " +
        "version may refuse options that AL uses. Update the agent and start it again.";
    private const string Ssh = "ssh";
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(5);

    /// <summary>A saved SSH pane that has no terminal yet.</summary>
    internal static EndedPane NotConnected { get; } =
        new("This pane is not connected", [EndedPaneAction.Reconnect, EndedPaneAction.ClosePane], null);

    /// <summary>A pane of a reopened screen whose terminal is gone and that nothing started.</summary>
    internal static EndedPane NotStarted(bool shell, bool agent) => new(Gone, agent
        ? [EndedPaneAction.StartAgain, EndedPaneAction.NewConversation, EndedPaneAction.ClosePane]
        : shell ? [EndedPaneAction.StartAgain, EndedPaneAction.ClosePane] : [EndedPaneAction.ClosePane]);

    /// <summary>Null when the pane closes by itself.</summary>
    /// <param name="shell">The shell or agent as the host named it.</param>
    /// <param name="name">What the person calls the terminal.</param>
    /// <param name="end">None when the host no longer remembers the terminal.</param>
    internal static EndedPane? Decide(string shell, string name, SessionEnd? end, bool hostRestarted)
    {
        if (hostRestarted || end?.Reason == SessionEndReason.Shutdown) return new(Restarted, Again(shell));
        // AL ended it on purpose.
        if (end?.Reason == SessionEndReason.Closed) return null;
        if (end is not { Reason: SessionEndReason.Exited, ExitCode: { } code }) return new(Gone, Again(shell));
        if (shell == Ssh && code == 255)
            return new(LostSsh, [EndedPaneAction.Reconnect, EndedPaneAction.ClosePane], LostSshRole);
        var ended = code == 0 ? $"{name} ended" : $"{name} ended with code {code}";
        if (AgentCatalog.BuiltIn.Find(shell) is null) return code == 0 ? null : new(ended, Again(shell));
        return new(TimeSpan.FromMilliseconds(end.RanMilliseconds) < StartLimit ? AgentRefused : ended,
            [EndedPaneAction.StartAgain, EndedPaneAction.NewConversation, EndedPaneAction.ClosePane]);
    }

    // A command-line tool and an extension terminal have no profile that a pane could start again.
    private static EndedPaneAction[] Again(string shell) =>
        shell == Ssh || shell == KnownShells.Custom || KnownShells.Find(shell) is not null ||
        AgentCatalog.BuiltIn.Find(shell) is not null
            ? [EndedPaneAction.StartAgain, EndedPaneAction.ClosePane] : [EndedPaneAction.ClosePane];
}
