using AL.Agents;

namespace AL.Desktop;

/// <summary>
/// The services that every window of this process shares, created in the order in which they need each other. A
/// window gets one set in its constructor, so that two sets can live side by side in a check. UI thread only, except
/// the creation of a set and its stores: background work asks for those.
/// </summary>
internal sealed class AppServices
{
    private static readonly Lazy<AppServices> current = new(() => new AppServices());

    /// <summary>The set of this process, for callers that are not given one yet.</summary>
    internal static AppServices Current => current.Value;

    /// <param name="stores">Where the saved sessions are. Null for the folder of the user or of the test run.</param>
    internal AppServices(WorkspaceStores? stores = null)
    {
        Stores = stores ?? WorkspaceStores.OfProcess();
        Preferences = new PreferenceBroadcast();
        SessionProfiles = new AgentSessionProfiles();
        AgentStates = new AgentStates();
        Conversations = new AgentConversations();
        Accounts = new AgentAccounts(SessionProfiles, AgentProfileStore.OpenDefault);
        Titles = new AgentPaneTitle(Accounts);
        SignIns = new AgentSignInStates(AgentCatalog.BuiltIn, new AgentSignInChecks(AgentCatalog.BuiltIn));
        Attention = AgentAttentionMonitor.ForOpenWindows(AgentStates);
        Assistant = new AssistantService(AgentStates, Stores);
        Voice = new VoiceServices(Assistant);
        Assistant.VoiceReset += Voice.Clear;
    }

    internal WorkspaceStores Stores { get; }
    internal PreferenceBroadcast Preferences { get; }
    internal AgentSessionProfiles SessionProfiles { get; }
    internal AgentStates AgentStates { get; }
    internal AgentConversations Conversations { get; }
    internal AgentAccounts Accounts { get; }
    internal AgentPaneTitle Titles { get; }
    internal AgentSignInStates SignIns { get; }
    internal AgentAttentionMonitor Attention { get; }
    internal AssistantService Assistant { get; }
    internal VoiceServices Voice { get; }

    private void EndVoice()
    {
        Assistant.VoiceReset -= Voice.Clear;
        Voice.Dispose();
    }

    /// <summary>
    /// The services with a life of their own and the subscriptions between them. They start in this order and end in
    /// the reverse one, so the memory of Ask AL closes while the states it listens to are still there.
    /// </summary>
    internal ServiceStep[] Steps() =>
    [
        new("agent-accounts", Now(Accounts.Connect), Now(Accounts.Disconnect)),
        new("agent-attention", Now(Attention.Start), Now(Attention.Stop)),
        new("voice", () => Task.CompletedTask, Now(EndVoice)),
        new("ask-al", Now(Assistant.Start), Assistant.EndAsync)
    ];

    private static Func<Task> Now(Action action) => () =>
    {
        action();
        return Task.CompletedTask;
    };
}
