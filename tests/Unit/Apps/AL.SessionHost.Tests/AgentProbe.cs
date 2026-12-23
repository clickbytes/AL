namespace AL.SessionHost.Tests;

/// <summary>
/// This test program also stands in for an agent CLI: it reports what it was started with into its
/// configuration directory and waits until its terminal closes.
/// </summary>
internal static class AgentProbe
{
    internal const string Switch = "AL_AGENT_PROBE";
    internal const string Report = "probe.txt";
    internal static readonly string[] Reported =
        ["CLAUDE_CONFIG_DIR", "CODEX_HOME", "ANTHROPIC_API_KEY", "CODEX_API_KEY", "CLAUDECODE",
            "CLAUDE_CODE_MESSAGING_TOKEN", "CLAUDE_CODE_MESSAGING_SOCKET", "PATH", "AL_AGENT_INHERITED", AL.Agents.InheritedAccount.Marker];

    internal static bool Requested => Environment.GetEnvironmentVariable(Switch) == "1";

    internal static void Run(string[] args)
    {
        // Only ever write into a fixture, never into a configuration directory that the test inherited.
        var directory = new[] { "CLAUDE_CONFIG_DIR", "CODEX_HOME" }.Select(Environment.GetEnvironmentVariable)
            .FirstOrDefault(path => Path.GetFileName(Path.GetDirectoryName(path))?
                .StartsWith(AgentFixture.Prefix, StringComparison.Ordinal) == true);
        if (directory is null) return;
        var lines = Reported.Select(name => $"{name}={Environment.GetEnvironmentVariable(name)}")
            .Append($"ARGUMENTS={string.Join('|', args)}");
        var report = Path.Combine(directory, Report);
        File.WriteAllLines(report + ".partial", lines);
        File.Move(report + ".partial", report, overwrite: true);
        Console.ReadLine();
    }
}
