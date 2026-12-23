using AL.Workspaces;

namespace AL.Desktop;

/// <summary>The account to save with a pane: that of the last terminal it showed.</summary>
internal static class PaneAgentProfile
{
    internal static Guid? For(Guid? sessionId, AgentSessionProfiles live, WorkspacePaneSnapshot? saved)
    {
        // A saved account belongs to the saved terminal. Another terminal in the same pane does not inherit it.
        if (sessionId is { } id)
            return live.LastKnown(id) ?? (saved?.Session?.SessionId == id ? saved.AgentProfileId : null);
        return saved?.AgentProfileId ?? (saved?.Session is { } link ? live.LastKnown(link.SessionId) : null);
    }
}
