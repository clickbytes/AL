using System.Text.Json;

namespace AL.Agents;

/// <summary>The settings of Claude Code that replace a login.</summary>
internal static class ClaudeCodeSettings
{
    private const string Policy = @"SOFTWARE\Policies\ClaudeCode";

    // "Claude Code settings" and "Deploy managed settings" in the Claude Code documentation. On Windows both project
    // files are read from the working folder only, not from its parents or the repository root.
    internal static IReadOnlyList<AgentSettingsSource> Sources(IReadOnlyList<string> variables)
    {
        // "Settings reference": a repository file cannot set the gateway, and only a managed source enforces the
        // organization.
        string[] project = [.. variables, "apiKeyHelper", "forceLoginMethod"];
        string[] account = [.. project, "forceLoginGatewayUrl"];
        string[] managed = [.. account, "forceLoginOrgUUID"];
        IReadOnlyList<string>? Find(string text) => Read(text, variables);
        AgentSettingsSource Source(AgentSettingsScope scope, AgentSettingsPlace place, string[] names) =>
            new(scope, place, names, Find);
        return
        [
            Source(AgentSettingsScope.Account, new AgentSettingsFile("settings.json"), account),
            Source(AgentSettingsScope.Managed, new AgentSettingsFile(@"ClaudeCode\managed-settings.json"), managed),
            Source(AgentSettingsScope.Managed, new AgentSettingsFolder(@"ClaudeCode\managed-settings.d", ".json"), managed),
            Source(AgentSettingsScope.Managed, new AgentSettingsRegistryValue(AgentRegistryHive.LocalMachine, Policy, "Settings"), managed),
            Source(AgentSettingsScope.Managed, new AgentSettingsRegistryValue(AgentRegistryHive.CurrentUser, Policy, "Settings"), managed)
                with { OnlyWithoutOthers = true },
            Source(AgentSettingsScope.Project, new AgentSettingsFile(@".claude\settings.json"), project),
            Source(AgentSettingsScope.Project, new AgentSettingsFile(@".claude\settings.local.json"), project)
        ];
    }

    // "apiKeyHelper" supplies a key of its own, and "env" is applied after AL has cleaned the environment.
    private static List<string>? Read(string text, IReadOnlyList<string> variables)
    {
        // An empty file sets nothing.
        if (string.IsNullOrWhiteSpace(text)) return [];
        try
        {
            using var json = JsonDocument.Parse(text,
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (json.RootElement.ValueKind != JsonValueKind.Object) return null;
            var found = new List<string>();
            foreach (var property in json.RootElement.EnumerateObject())
            {
                if (!IsSet(property.Value)) continue;
                // A variable counts only inside "env".
                if (!property.NameEquals("env"))
                {
                    if (!variables.Contains(property.Name)) found.Add(property.Name);
                }
                else if (property.Value.ValueKind == JsonValueKind.Object)
                    foreach (var variable in property.Value.EnumerateObject())
                        if (IsSet(variable.Value) && !IsTurnedOff(variable) && variables.FirstOrDefault(name =>
                            name.Equals(variable.Name, StringComparison.OrdinalIgnoreCase)) is { } known) found.Add(known);
            }
            return found;
        }
        catch (Exception failure) when (failure is JsonException or InvalidOperationException) { return null; }
    }

    // "Environment variables": these values turn an on/off variable off.
    private static bool IsTurnedOff(JsonProperty variable) =>
        variable.Name.StartsWith("CLAUDE_CODE_USE_", StringComparison.OrdinalIgnoreCase) &&
        variable.Value.ToString().ToLowerInvariant() is "0" or "false" or "no" or "off";

    private static bool IsSet(JsonElement value) =>
        value.ValueKind != JsonValueKind.Null && (value.ValueKind != JsonValueKind.String || !value.ValueEquals(""));
}
