using AL.Agents;
using AL.Session.Contracts;
using global::Modules;

namespace AL.SessionHost;

internal sealed record AgentBinding(IAgentAdapter Adapter, AgentAccount Account, TerminalLaunchContext Context);

/// <summary>Turns a profile ID into the adapter and launch context. Every refusal precedes a process start.</summary>
internal sealed class AgentLaunchPolicy(Func<AgentProfileStore> profiles, AgentCatalog catalog)
{
    internal AgentBinding Bind(Guid profileId)
    {
        var profile = Find(profileId) ?? throw new ModuleError(SessionErrorCodes.UnknownAgentProfile);
        var adapter = catalog.Find(profile.AdapterId) ?? throw new ModuleError(SessionErrorCodes.UnsupportedAgent);
        // Checked again here, because the folder can change after the profile was saved.
        if (profile.Account is ConfigDirectoryAccount account && !AgentProfileDirectory.IsAvailable(account.Directory))
            throw new ModuleError(SessionErrorCodes.AgentDirectoryUnavailable);
        AgentEnvironment changes;
        try { changes = adapter.EnvironmentFor(profile.Account); }
        catch (NotSupportedException) { throw new ModuleError(SessionErrorCodes.UnsupportedAgent); }
        var environment = changes.ApplyTo(HostEnvironment());
        InheritedAccount.Mark(environment, changes);
        return new(adapter, profile.Account, new(environment, TerminalJobLimits.Agent));
    }

    internal static string[] Arguments(IAgentAdapter adapter, AgentStartMode start, string? conversationId,
        Guid? newConversation = null)
    {
        try
        {
            return start switch
            {
                AgentStartMode.New when conversationId is null =>
                    [.. adapter.SessionArguments, .. newConversation is { } id ? adapter.NewConversationArguments(id) : []],
                AgentStartMode.PickConversation when conversationId is null => [.. adapter.SessionArguments, .. adapter.ResumeArguments(null)],
                AgentStartMode.Resume when conversationId is not null => [.. adapter.SessionArguments, .. adapter.ResumeArguments(conversationId)],
                AgentStartMode.Fork when conversationId is not null => [.. adapter.SessionArguments, .. adapter.ForkArguments(conversationId)],
                AgentStartMode.SignIn when conversationId is null => [.. adapter.SignInArguments],
                _ => throw new ModuleError(SessionErrorCodes.InvalidAgentLaunch)
            };
        }
        catch (Exception failure) when (failure is ArgumentException or NotSupportedException)
        {
            throw new ModuleError(SessionErrorCodes.InvalidAgentLaunch);
        }
    }

    private AgentProfile? Find(Guid id)
    {
        try { return profiles().Find(id); }
        catch (Exception failure) when (failure is IOException or InvalidDataException or UnauthorizedAccessException
            or NotSupportedException or InvalidOperationException)
        {
            throw new ModuleError(SessionErrorCodes.AgentProfilesUnreadable);
        }
    }

    private static IEnumerable<KeyValuePair<string, string>> HostEnvironment()
    {
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            var name = (string)entry.Key;
            // Windows keeps per-drive folders in names that begin with '='. They are not variables.
            if (name.Length > 0 && !name.Contains('=')) yield return new(name, (string?)entry.Value ?? "");
        }
    }
}
