using AL.Agents;

namespace AL.Desktop;

internal sealed record RecoveryAccountChoice(Guid? ProfileId, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Which accounts a saved tool may resume on. It never substitutes one account for another.</summary>
internal static class RecoveryAccounts
{
    internal static bool Uses(string tool) => AgentCatalog.BuiltIn.Find(tool) is not null;

    internal static AgentProfile[] For(string tool, IReadOnlyList<AgentProfile> profiles) =>
        profiles.Where(profile => profile.AdapterId == tool).ToArray();

    /// <summary>The settings list. A saved account that cannot be offered stays selectable, so that saving keeps it.</summary>
    internal static RecoveryAccountChoice[] Choices(string tool, Guid? saved, IReadOnlyList<AgentProfile> profiles)
    {
        List<RecoveryAccountChoice> choices = [new(null, "Choose when resuming")];
        choices.AddRange(For(tool, profiles).Select(profile => new RecoveryAccountChoice(profile.Id, profile.Name)));
        if (saved is not null && choices.All(choice => choice.ProfileId != saved))
            choices.Add(new(saved, "Saved account (unavailable)"));
        return choices.ToArray();
    }

    internal static string Explain(string tool, Guid? saved, IReadOnlyList<AgentProfile> profiles)
    {
        var accounts = For(tool, profiles);
        if (saved is not null && accounts.All(profile => profile.Id != saved))
            return "The saved account is no longer available. Choose another account before resuming.";
        return accounts.Length == 0 ? NoAccount(tool) : "Conversations are kept by the account that started them.";
    }

    internal static string NoAccount(string tool) =>
        $"No {Name(tool)} account is set up. Add one in Settings before resuming.";

    /// <summary>Why the account cannot be used, or null. Without a tool, an account of any agent is accepted.</summary>
    internal static string? Refusal(string? tool, Guid profileId, IReadOnlyList<AgentProfile> profiles,
        Func<string, bool> folderAvailable)
    {
        if (profiles.FirstOrDefault(profile => profile.Id == profileId) is not { } profile)
            return "The saved account no longer exists. Nothing was started.";
        if (tool is not null && profile.AdapterId != tool || AgentCatalog.BuiltIn.Find(profile.AdapterId) is null)
            return $"Account “{profile.Name}” does not belong to {Name(tool ?? profile.AdapterId)}. Nothing was started.";
        return profile.Account is ConfigDirectoryAccount account && folderAvailable(account.Directory) ? null
            : $"The folder of account “{profile.Name}” is unavailable. Nothing was started.";
    }

    private static string Name(string tool) => AgentCatalog.BuiltIn.Find(tool)?.DisplayName ?? tool;
}
