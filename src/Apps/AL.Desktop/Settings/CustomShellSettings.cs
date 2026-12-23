namespace AL.Desktop;

/// <summary>The user's own shell: one executable and a list of separate arguments, never a command line.</summary>
internal sealed record CustomShellSettings(string ExecutablePath, string[] Arguments)
{
    internal const int MaximumArguments = 32;
    private const int MaximumLength = 4096;
    // The host refuses a longer argument.
    private const int MaximumArgumentLength = 2048;

    internal string FileName => Path.GetFileName(ExecutablePath);

    internal static string[] ReadArguments(string text) =>
        text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);

    internal bool IsValid() =>
        ExecutablePath is { Length: >= 3 and <= MaximumLength } && Path.IsPathFullyQualified(ExecutablePath) &&
        !ExecutablePath.Any(char.IsControl) && Arguments is { Length: <= MaximumArguments } &&
        Arguments.All(argument => argument is { Length: <= MaximumArgumentLength } && !argument.Any(char.IsControl)) &&
        Arguments.Sum(argument => argument.Length) <= MaximumLength;
}
