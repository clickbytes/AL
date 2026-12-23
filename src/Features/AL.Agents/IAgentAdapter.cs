namespace AL.Agents;

/// <summary>
/// Everything AL knows about one agent CLI. An adapter only describes: it starts no process and opens no
/// configuration or credential file.
/// </summary>
public interface IAgentAdapter
{
    /// <summary>Stable lowercase ID that is saved in profiles.</summary>
    string Id { get; }
    string DisplayName { get; }

    /// <summary>Executable file name without an extension.</summary>
    string ExecutableName { get; }

    /// <summary>
    /// Native executables that a package wrapper of this CLI starts, relative to the wrapper's folder, most specific
    /// first. Empty when the CLI is installed as a native executable.
    /// </summary>
    IReadOnlyList<string> PackagedExecutables { get; }

    IReadOnlyList<string> SignInArguments { get; }
    IReadOnlyList<string> StatusArguments { get; }

    /// <summary>Returns the changes that bind a process to the account.</summary>
    /// <exception cref="NotSupportedException">The CLI cannot use this kind of account.</exception>
    AgentEnvironment EnvironmentFor(AgentAccount account);

    /// <summary>Interprets a finished status command. Unexpected output is <see cref="AgentSignInState.Unknown"/>.</summary>
    AgentSignInState ReadStatus(AgentCommandResult result);

    /// <summary>Returns arguments that resume one conversation, or open the CLI's own picker without an ID.</summary>
    /// <exception cref="ArgumentException">The ID is not a conversation ID of this CLI.</exception>
    IReadOnlyList<string> ResumeArguments(string? conversationId);
}
