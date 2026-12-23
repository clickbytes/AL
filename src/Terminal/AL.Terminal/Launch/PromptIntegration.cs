using System.Collections;

namespace AL.Terminal;

/// <summary>What a shell gets so that it marks its prompts (OSC 133) and reports its folder (OSC 9;9).</summary>
/// <param name="Arguments">Added after the arguments of the shell.</param>
/// <param name="Variables">Changes the environment that the shell would get.</param>
internal sealed record PromptIntegration(string? Arguments = null, Action<IDictionary<string, string>>? Variables = null)
{
    internal string Extend(string arguments) => Arguments is null ? arguments : $"{arguments} {Arguments}";

    /// <summary>
    /// The environment block of the shell. <paramref name="given"/> is null for a shell that inherits the environment
    /// of the host, and so is the result when nothing is added to it.
    /// </summary>
    internal char[]? Environment(IReadOnlyDictionary<string, string>? given)
    {
        if (given is null && Variables is null) return null;
        var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (given is null)
            foreach (DictionaryEntry entry in System.Environment.GetEnvironmentVariables())
                variables[(string)entry.Key] = (string?)entry.Value ?? "";
        else
            foreach (var (name, value) in given)
                variables[name] = value;
        Variables?.Invoke(variables);
        return EnvironmentBlock.Build(variables);
    }
}
