using static AL.Agents.Tests.Checks;

namespace AL.Agents.Tests;

/// <summary>Rules that every adapter must meet, whatever CLI it describes.</summary>
internal static class AdapterContract
{
    private sealed record UnknownAccount : AgentAccount;

    internal static void Verify(IAgentAdapter adapter)
    {
        var id = adapter.Id;
        Check(adapter.DisplayName.Length > 0 && adapter.ExecutableName.Length > 0 &&
            Path.GetFileNameWithoutExtension(adapter.ExecutableName) == adapter.ExecutableName, $"{id}: names");
        Check(adapter.PackagedExecutables.All(path => !Path.IsPathRooted(path) && !path.Contains(':') &&
            !path.Split('\\', '/').Contains("..") &&
            Path.GetFileName(path) == adapter.ExecutableName + ".exe"), $"{id}: packaged executables");
        Check(adapter.DefaultFolder.Length > 1 && adapter.AccountEntries.Count > 0 &&
            adapter.AccountEntries.Append(adapter.DefaultFolder).All(name => Path.GetFileName(name) == name), $"{id}: account folder");
        Check(adapter.SignInArguments.Count > 0 && adapter.StatusArguments.Count > 0, $"{id}: account commands");

        const string first = @"C:\profiles\first", second = @"C:\profiles\second";
        var environment = adapter.EnvironmentFor(new ConfigDirectoryAccount(first));
        Check(environment.Set.Values.Contains(first), $"{id}: the profile directory is set");
        Check(!adapter.EnvironmentFor(new ConfigDirectoryAccount(second)).Set.Values.Contains(first), $"{id}: profiles are separate");
        Refuses<NotSupportedException>(() => adapter.EnvironmentFor(new UnknownAccount()), $"{id}: unknown account kind");

        var inherited = environment.Remove.Concat(environment.Set.Keys)
            .Select(name => KeyValuePair.Create(name.ToLowerInvariant(), "inherited")).Append(new("KEEP", "kept")).ToArray();
        var applied = environment.ApplyTo(inherited);
        Check(!applied.ContainsValue("inherited") && applied["KEEP"] == "kept" &&
            applied.Count == environment.Set.Count + 1, $"{id}: no inherited account variable survives");

        const string conversation = "0f8fad5b-d9cb-469f-a165-70867728950e";
        Check(adapter.ResumeArguments(conversation).Contains(conversation) &&
            !adapter.ResumeArguments(null).Contains(conversation), $"{id}: resume");
        Check(adapter.ForkArguments(conversation).Contains(conversation) &&
            !adapter.ForkArguments(conversation).SequenceEqual(adapter.ResumeArguments(conversation)), $"{id}: fork");
        foreach (var invalid in (string[])["", " ", "--help", "last", conversation + " ", "{" + conversation + "}", Guid.Empty.ToString()])
        {
            Refuses<ArgumentException>(() => adapter.ResumeArguments(invalid), $"{id}: invalid conversation '{invalid}'");
            Refuses<ArgumentException>(() => adapter.ForkArguments(invalid), $"{id}: invalid fork '{invalid}'");
        }

        foreach (var source in adapter.SettingsSources)
        {
            var place = source.Place switch
            {
                AgentSettingsFile file => file.Path,
                AgentSettingsFolder folder => folder.Path,
                _ => null
            };
            Check(source.Names.Count > 0 && (place is null || !Path.IsPathRooted(place) && !place.Contains(':') &&
                !place.Split('\\', '/').Contains("..") && !place.Contains("credentials", StringComparison.OrdinalIgnoreCase) &&
                !place.Contains("auth.json", StringComparison.OrdinalIgnoreCase)), $"{id}: settings source");
        }

        foreach (var result in (AgentCommandResult[])[new(1, "", ""), new(2, "unexpected", "failure"), new(-1, "{", "")])
            Check(adapter.ReadStatus(result) == AgentSignInState.Unknown, $"{id}: unexpected status output");
    }
}
