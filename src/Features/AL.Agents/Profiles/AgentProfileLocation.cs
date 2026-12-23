namespace AL.Agents;

/// <summary>The path of the profile file that Desktop and SessionHost must agree on.</summary>
public static class AgentProfileLocation
{
    /// <summary>
    /// The file of the current user. A test instance, marked by <c>AL_SESSION_INSTANCE</c>, gets its own file in
    /// the temporary folder, so that it never reads or changes real profiles.
    /// </summary>
    public static string Resolve()
    {
        var isolated = Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) &&
            instance != Guid.Empty;
        var folder = isolated
            ? Path.Combine(Path.GetTempPath(), "AL-agent-tests", instance.ToString("N"))
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AL", "Agents");
        return Path.IsPathFullyQualified(folder) ? Path.Combine(folder, "profiles.json")
            : throw new InvalidOperationException("The agent profiles folder is unavailable.");
    }
}
