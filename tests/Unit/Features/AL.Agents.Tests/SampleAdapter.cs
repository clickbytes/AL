namespace AL.Agents.Tests;

internal sealed class SampleAdapter(string id = "sample") : IAgentAdapter
{
    public string Id => id;
    public string DisplayName => "Sample";
    public string ExecutableName => "sample";
    public IReadOnlyList<string> PackagedExecutables => [@"node_modules\sample\bin\sample.exe"];
    public bool ProcessesCanShareLogin => true;
    public string DefaultFolder => ".sample";
    public IReadOnlyList<string> AccountEntries => ["sample.json"];
    public IReadOnlyList<string> SignInArguments => ["login"];
    public IReadOnlyList<string> StatusArguments => ["status"];

    public AgentEnvironment EnvironmentFor(AgentAccount account) => account is ConfigDirectoryAccount profile
        ? new([new("SAMPLE_HOME", profile.Directory)], ["SAMPLE_KEY"]) : throw new NotSupportedException();

    public AgentSignInState ReadStatus(AgentCommandResult result) =>
        result.ExitCode == 0 ? AgentSignInState.SignedIn : AgentSignInState.Unknown;

    // A source of its own, to show that the shared reader needs no change for a new CLI.
    public IReadOnlyList<AgentSettingsSource> SettingsSources =>
    [
        new(AgentSettingsScope.Account, new AgentSettingsFile("sample.ini"), ["endpoint"],
            text => text.Length == 0 ? null : text.Split('='))
    ];

    public IReadOnlyList<string> ResumeArguments(string? conversationId) => conversationId is null ? ["resume"]
        : Guid.TryParseExact(conversationId, "D", out var value) && value != Guid.Empty && conversationId.Length == 36
            ? ["resume", conversationId] : throw new ArgumentException("Invalid conversation.", nameof(conversationId));

    public IReadOnlyList<string> ForkArguments(string conversationId) => ["fork", .. ResumeArguments(conversationId).Skip(1)];
}
