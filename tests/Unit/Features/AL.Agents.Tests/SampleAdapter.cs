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

    public string? SettingsFile => null;
    public IReadOnlyList<string>? ReadLoginOverrides(string settings) => [];

    public IReadOnlyList<string> ResumeArguments(string? conversationId) => conversationId is null ? ["resume"]
        : Guid.TryParseExact(conversationId, "D", out var value) && value != Guid.Empty && conversationId.Length == 36
            ? ["resume", conversationId] : throw new ArgumentException("Invalid conversation.", nameof(conversationId));

    public IReadOnlyList<string> ForkArguments(string conversationId) => ["fork", .. ResumeArguments(conversationId).Skip(1)];
}
