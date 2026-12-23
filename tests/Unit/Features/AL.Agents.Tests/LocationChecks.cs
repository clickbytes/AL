using static AL.Agents.Tests.Checks;

namespace AL.Agents.Tests;

/// <summary>Compares paths only: neither case reads or writes a profile file.</summary>
internal static class LocationChecks
{
    internal static void Run()
    {
        const string variable = "AL_SESSION_INSTANCE";
        var previous = Environment.GetEnvironmentVariable(variable);
        try
        {
            var production = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AL", "Agents", "profiles.json");
            foreach (var ordinary in (string?[])[null, "", "not-a-guid", Guid.Empty.ToString()])
            {
                Environment.SetEnvironmentVariable(variable, ordinary);
                Check(AgentProfileLocation.Resolve() == production, $"production profile file for '{ordinary}'");
            }
            var instance = Guid.NewGuid();
            Environment.SetEnvironmentVariable(variable, instance.ToString("D"));
            Check(AgentProfileLocation.Resolve() == Path.Combine(Path.GetTempPath(), "AL-agent-tests",
                instance.ToString("N"), "profiles.json"), "a test instance has its own profile file");
        }
        finally { Environment.SetEnvironmentVariable(variable, previous); }
    }
}
