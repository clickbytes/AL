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

    /// <summary>
    /// False when processes that refresh one login at the same time can lose it, so that starting a second one
    /// needs a warning.
    /// </summary>
    bool ProcessesCanShareLogin { get; }

    /// <summary>The folder in the user profile that the CLI uses when no other is configured.</summary>
    string DefaultFolder { get; }

    /// <summary>Files and folders that the CLI creates in an account folder. Any one of them identifies it by name.</summary>
    IReadOnlyList<string> AccountEntries { get; }

    IReadOnlyList<string> SignInArguments { get; }
    IReadOnlyList<string> StatusArguments { get; }

    /// <summary>Returns the changes that bind a process to the account.</summary>
    /// <exception cref="NotSupportedException">The CLI cannot use this kind of account.</exception>
    AgentEnvironment EnvironmentFor(AgentAccount account);

    /// <summary>Interprets a finished status command. Unexpected output is <see cref="AgentSignInState.Unknown"/>.</summary>
    AgentSignInState ReadStatus(AgentCommandResult result);

    /// <summary>
    /// The settings that can make the CLI use something else than the stored login. Empty when AL checks none.
    /// </summary>
    IReadOnlyList<AgentSettingsSource> SettingsSources { get; }

    /// <summary>Arguments of every start that opens a conversation. They precede the others and are empty for most CLIs.</summary>
    IReadOnlyList<string> SessionArguments => [];

    /// <summary>Arguments that give a new conversation this ID. Empty when the CLI always chooses its own.</summary>
    IReadOnlyList<string> NewConversationArguments(Guid id) => [];

    /// <summary>How to find the conversation of a running process, or null when the CLI does not tell.</summary>
    IAgentConversationLookup? Conversations => null;

    /// <summary>Returns arguments that resume one conversation, or open the CLI's own picker without an ID.</summary>
    /// <exception cref="ArgumentException">The ID is not a conversation ID of this CLI.</exception>
    IReadOnlyList<string> ResumeArguments(string? conversationId);

    /// <summary>Returns arguments that continue a copy of one conversation and leave the original unchanged.</summary>
    /// <exception cref="ArgumentException">The ID is not a conversation ID of this CLI.</exception>
    /// <exception cref="NotSupportedException">The CLI cannot copy a conversation.</exception>
    IReadOnlyList<string> ForkArguments(string conversationId);
}
