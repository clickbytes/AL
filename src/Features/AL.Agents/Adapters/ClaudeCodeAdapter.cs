using System.Text.Json;

namespace AL.Agents;

internal sealed class ClaudeCodeAdapter : IAgentAdapter
{
    // Each of these selects another credential, provider or endpoint ahead of the login in the profile directory.
    // Source: "Authentication precedence" and "Environment variables" in the Claude Code documentation.
    private static readonly string[] LoginOverrides =
    [
        "CLAUDE_CODE_USE_BEDROCK", "CLAUDE_CODE_USE_MANTLE", "CLAUDE_CODE_USE_VERTEX", "CLAUDE_CODE_USE_FOUNDRY",
        "CLAUDE_CODE_USE_ANTHROPIC_AWS", "CLAUDE_CODE_USE_ANTHROPIC_GOOGLE_CLOUD",
        "ANTHROPIC_AUTH_TOKEN", "ANTHROPIC_API_KEY", "ANTHROPIC_CUSTOM_HEADERS", "ANTHROPIC_BASE_URL",
        "CLAUDE_CODE_OAUTH_TOKEN", "CLAUDE_CODE_OAUTH_REFRESH_TOKEN", "CLAUDE_CODE_OAUTH_SCOPES",
        "ANTHROPIC_PROFILE", "ANTHROPIC_CONFIG_DIR", "ANTHROPIC_FEDERATION_RULE_ID", "ANTHROPIC_ORGANIZATION_ID",
        "ANTHROPIC_WORKSPACE_ID", "ANTHROPIC_SERVICE_ACCOUNT_ID", "ANTHROPIC_IDENTITY_TOKEN",
        "ANTHROPIC_IDENTITY_TOKEN_FILE"
    ];

    // These describe a parent Claude Code session, when AL itself was started from one.
    private static readonly string[] Removed =
        [.. LoginOverrides, "CLAUDECODE", "CLAUDE_CODE_MESSAGING_TOKEN", "CLAUDE_CODE_MESSAGING_SOCKET"];

    public string Id => "claude";
    public string DisplayName => "Claude Code";
    public string ExecutableName => "claude";
    public IReadOnlyList<string> PackagedExecutables { get; } = [];
    public bool ProcessesCanShareLogin => true;
    public string DefaultFolder => ".claude";
    public IReadOnlyList<string> AccountEntries { get; } = [".credentials.json", ".claude.json", "settings.json", "projects"];
    public IReadOnlyList<string> SignInArguments { get; } = ["auth", "login"];
    public IReadOnlyList<string> StatusArguments { get; } = ["auth", "status", "--json"];

    public AgentEnvironment EnvironmentFor(AgentAccount account) => account switch
    {
        ConfigDirectoryAccount profile => new([new("CLAUDE_CONFIG_DIR", profile.Directory)], Removed),
        _ => throw new NotSupportedException("Claude Code needs a configuration directory.")
    };

    public AgentSignInState ReadStatus(AgentCommandResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        try
        {
            using var json = JsonDocument.Parse(result.Output);
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("loggedIn", out var loggedIn)) return AgentSignInState.Unknown;
            return (loggedIn.ValueKind, result.ExitCode) switch
            {
                (JsonValueKind.True, 0) => AgentSignInState.SignedIn,
                (JsonValueKind.False, 1) => AgentSignInState.SignedOut,
                _ => AgentSignInState.Unknown
            };
        }
        catch (JsonException) { return AgentSignInState.Unknown; }
    }

    public string? SettingsFile => "settings.json";

    // "apiKeyHelper" supplies a key of its own, and "env" is applied after AL has cleaned the environment.
    public IReadOnlyList<string>? ReadLoginOverrides(string settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        try
        {
            using var json = JsonDocument.Parse(settings,
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (json.RootElement.ValueKind != JsonValueKind.Object) return null;
            var found = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in json.RootElement.EnumerateObject())
            {
                if (property.NameEquals("apiKeyHelper") && IsSet(property.Value)) found.Add("apiKeyHelper");
                if (!property.NameEquals("env") || property.Value.ValueKind != JsonValueKind.Object) continue;
                foreach (var variable in property.Value.EnumerateObject())
                {
                    // The name from the list is reported, so that no text of the file leaves this method.
                    var known = LoginOverrides.FirstOrDefault(name => name.Equals(variable.Name, StringComparison.OrdinalIgnoreCase));
                    if (known is not null && IsSet(variable.Value)) found.Add(known);
                }
            }
            return [.. found.Order(StringComparer.Ordinal)];
        }
        catch (JsonException) { return null; }
    }

    private static bool IsSet(JsonElement value) =>
        value.ValueKind != JsonValueKind.Null && (value.ValueKind != JsonValueKind.String || !value.ValueEquals(""));

    public IReadOnlyList<string> ResumeArguments(string? conversationId) =>
        conversationId is null ? ["--resume"] : ["--resume", ConversationId.Require(conversationId)];

    public IReadOnlyList<string> ForkArguments(string conversationId) =>
        ["--resume", ConversationId.Require(conversationId), "--fork-session"];
}
