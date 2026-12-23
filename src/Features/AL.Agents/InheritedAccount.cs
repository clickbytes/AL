namespace AL.Agents;

/// <summary>
/// Keeps an account inside its own processes. AL can be started from an agent terminal, and its host would then pass
/// that account on to every ordinary shell.
/// </summary>
public static class InheritedAccount
{
    /// <summary>Names the account variables that AL set in this process, separated by semicolons.</summary>
    public const string Marker = "AL_AGENT_VARIABLES";

    /// <summary>Records in the environment of an account process which variables bind it to the account.</summary>
    public static void Mark(IDictionary<string, string> environment, AgentEnvironment changes)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(changes);
        environment[Marker] = string.Join(';', changes.Set.Keys);
    }

    /// <summary>
    /// Undoes an inherited account in this process. A value that the user set for Windows itself comes back;
    /// a variable that AL did not set stays as it is.
    /// </summary>
    public static void Clear(Func<string, string?>? userValue = null)
    {
        if (Environment.GetEnvironmentVariable(Marker) is not { } names) return;
        userValue ??= name => Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User)
            ?? Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine);
        foreach (var name in names.Split(';', StringSplitOptions.RemoveEmptyEntries))
            Environment.SetEnvironmentVariable(name, userValue(name));
        Environment.SetEnvironmentVariable(Marker, null);
    }
}
