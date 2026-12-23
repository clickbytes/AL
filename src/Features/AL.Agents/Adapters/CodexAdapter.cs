namespace AL.Agents;

internal sealed class CodexAdapter : IAgentAdapter
{
    // All but the last replace the stored login. CODEX_SQLITE_HOME moves conversation state out of the profile.
    // OPENAI_API_KEY is left alone: Codex ignores it for its own login, and other tools may need it.
    private static readonly string[] Overrides =
    [
        "CODEX_API_KEY", "CODEX_ACCESS_TOKEN", "OPENAI_FEDERATION_RULE_ID", "OPENAI_IDENTITY_TOKEN_FILE",
        "OPENAI_IDENTITY_TOKEN_SOURCE", "OPENAI_WORKLOAD_IDENTITY_CONTEXT", "CODEX_SQLITE_HOME"
    ];

    public string Id => "codex";
    public string DisplayName => "Codex";
    public string ExecutableName => "codex";

    // The platform package of an npm installation, nested under the CLI package or hoisted beside it.
    public IReadOnlyList<string> PackagedExecutables { get; } =
    [
        @"node_modules\@openai\codex\node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc\bin\codex.exe",
        @"node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc\bin\codex.exe"
    ];

    // The refresh lock of codex-cli 0.178 works only inside one process.
    public bool ProcessesCanShareLogin => false;
    public string DefaultFolder => ".codex";
    public IReadOnlyList<string> AccountEntries { get; } = ["auth.json", "config.toml", "sessions"];
    public IReadOnlyList<string> SignInArguments { get; } = ["login"];
    public IReadOnlyList<string> StatusArguments { get; } = ["login", "status"];

    public AgentEnvironment EnvironmentFor(AgentAccount account) => account switch
    {
        ConfigDirectoryAccount profile => new([new("CODEX_HOME", profile.Directory)], Overrides),
        _ => throw new NotSupportedException("Codex needs a configuration directory.")
    };

    // Codex reports the state as text, and exit code 1 also covers a damaged configuration.
    public AgentSignInState ReadStatus(AgentCommandResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.ExitCode == 0) return AgentSignInState.SignedIn;
        return result.ExitCode == 1 && (HasSignedOutLine(result.Output) || HasSignedOutLine(result.Error))
            ? AgentSignInState.SignedOut : AgentSignInState.Unknown;
    }

    private static bool HasSignedOutLine(string text) =>
        text.Split('\n').Any(line => line.Trim().Equals("Not logged in", StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<AgentSettingsSource> SettingsSources { get; } = CodexSettings.Sources;

    // Without this Codex joins a background server of the account when one runs. The work would then run in a process
    // outside the pane and its limits.
    public IReadOnlyList<string> SessionArguments { get; } = ["--no-daemon", .. CodexConversations.TitleArguments];

    public IAgentConversationLookup Conversations { get; } = new CodexConversations();

    public IReadOnlyList<string> ResumeArguments(string? conversationId) =>
        conversationId is null ? ["resume"] : ["resume", ConversationId.Require(conversationId)];

    public IReadOnlyList<string> ForkArguments(string conversationId) => ["fork", ConversationId.Require(conversationId)];
}
