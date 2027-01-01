namespace AL.Terminal;

/// <summary>How one built-in shell is found and started. The ID is one of <c>KnownShells.BuiltIn</c>.</summary>
internal interface IShellAdapter
{
    string Id { get; }

    /// <summary>The executable to start, or null when the shell is not available on this computer.</summary>
    string? Locate();

    /// <param name="userProfile">Run the user's own startup files. Always false for a shell without that choice.</param>
    string Arguments(bool userProfile);

    /// <summary>
    /// How the shell is made to mark its prompts, with and without the startup files of the person, or null when it
    /// starts unchanged.
    /// </summary>
    PromptIntegration? Prompts() => null;
}
