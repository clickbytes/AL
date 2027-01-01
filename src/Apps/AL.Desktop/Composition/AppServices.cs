using AL.Agents;

namespace AL.Desktop;

/// <summary>
/// The services that every window of this process shares, created in the order in which they need each other. A
/// window gets one set in its constructor, so that two sets can live side by side in a check. UI thread only.
/// </summary>
internal sealed class AppServices
{
    private static AppServices? current;

    /// <summary>The set of this process, for callers that are not given one yet.</summary>
    internal static AppServices Current => current ??= new AppServices();

    internal AppServices()
    {
        Preferences = new PreferenceBroadcast();
        SessionProfiles = new AgentSessionProfiles();
        AgentStates = new AgentStates();
        Conversations = new AgentConversations();
        Accounts = new AgentAccounts(SessionProfiles, AgentProfileStore.OpenDefault);
        SignIns = new AgentSignInStates(AgentCatalog.BuiltIn, new AgentSignInChecks(AgentCatalog.BuiltIn));
        Attention = AgentAttentionMonitor.ForOpenWindows(AgentStates);
        Assistant = new AssistantService(AgentStates);
    }

    internal PreferenceBroadcast Preferences { get; }
    internal AgentSessionProfiles SessionProfiles { get; }
    internal AgentStates AgentStates { get; }
    internal AgentConversations Conversations { get; }
    internal AgentAccounts Accounts { get; }
    internal AgentSignInStates SignIns { get; }
    internal AgentAttentionMonitor Attention { get; }
    internal AssistantService Assistant { get; }
}
