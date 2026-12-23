using Tomlyn;
using Tomlyn.Parsing;
using Tomlyn.Syntax;

namespace AL.Agents;

/// <summary>The settings in config.toml of Codex that change the provider, the endpoint or the sign-in.</summary>
internal static class CodexSettings
{
    private const string Provider = "model_provider";

    // "Configuration Reference" and "Advanced Configuration" in the Codex documentation. A project file cannot set
    // the provider or an endpoint, so none is read. "model_providers" only defines what "model_provider" selects,
    // and a profile file is used only when the user passes --profile.
    internal static IReadOnlyList<AgentSettingsSource> Sources { get; } =
    [
        new(AgentSettingsScope.Account, new AgentSettingsFile("config.toml"),
            [Provider, "openai_base_url", "chatgpt_base_url", "forced_login_method", "forced_chatgpt_workspace_id"], Read)
    ];

    // Only the keys of the top table count. Its validation refuses duplicate keys and too deep nesting.
    private static List<string>? Read(string text)
    {
        try
        {
            var document = SyntaxParser.Parse(text, validate: true);
            if (document.HasErrors) return null;
            var found = new List<string>();
            foreach (var entry in document.KeyValues)
            {
                // A dotted key sets something inside a table.
                if (entry.Key is not { DotKeys.ChildrenCount: 0 } path || Name(path.Key) is not { } key) continue;
                var value = (entry.Value as StringValueSyntax)?.Value;
                // The built-in provider is the one of the stored login.
                if (value != "" && !(key == Provider && value == "openai")) found.Add(key);
            }
            return found;
        }
        catch (TomlException) { return null; }
    }

    private static string? Name(BareKeyOrStringValueSyntax? key) => key switch
    {
        BareKeySyntax bare => bare.Key?.Text,
        StringValueSyntax quoted => quoted.Value,
        _ => null
    };
}
