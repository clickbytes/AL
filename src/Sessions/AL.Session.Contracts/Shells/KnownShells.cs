namespace AL.Session.Contracts;

/// <summary>Which prompt a shell shows when it runs without a user profile. It is a hint only, because a prompt can be forged.</summary>
public enum ShellPrompt { None, PowerShell, Cmd }

/// <param name="Id">The name in the protocol, in settings and in saved layouts.</param>
/// <param name="HasUserProfile">The shell can also start with the user's own startup files.</param>
public sealed record ShellDescriptor(string Id, string DisplayName, ShellPrompt Prompt, bool HasUserProfile);

/// <summary>The shells that AL knows. The host decides which of them are available.</summary>
public static class KnownShells
{
    /// <summary>The executable that the user chose. It starts as an approved command-line tool, not as a built-in shell.</summary>
    public const string Custom = "custom";

    private const string ProfileSuffix = "+profile";

    /// <summary>In default preference order.</summary>
    public static IReadOnlyList<ShellDescriptor> BuiltIn { get; } =
    [
        new("pwsh", "PowerShell 7", ShellPrompt.PowerShell, true),
        new("powershell", "PowerShell", ShellPrompt.PowerShell, true),
        new("cmd", "Command Prompt", ShellPrompt.Cmd, true),
        new("git-bash", "Git Bash", ShellPrompt.None, true),
        new("wsl", "WSL", ShellPrompt.None, false)
    ];

    public static ShellDescriptor? Find(string id) => BuiltIn.FirstOrDefault(shell => shell.Id == id);

    /// <summary>
    /// The name that asks for the shell with the user's startup files. A host lists it next to the plain name when it
    /// supports it. The started session always reports the plain name.
    /// </summary>
    public static string WithProfile(string id) => id + ProfileSuffix;

    /// <summary>Splits a requested name into the shell and the choice of the user's startup files.</summary>
    public static (string Id, bool UserProfile) Parse(string requested) =>
        requested.EndsWith(ProfileSuffix, StringComparison.Ordinal)
            ? (requested[..^ProfileSuffix.Length], true) : (requested, false);
}
