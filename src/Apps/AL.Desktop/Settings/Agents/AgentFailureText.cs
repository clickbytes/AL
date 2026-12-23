namespace AL.Desktop;

/// <summary>Turns the failures of the profile store into words for the page.</summary>
internal static class AgentFailureText
{
    private const int SharingViolation = 32;

    internal static bool Handles(Exception failure) => failure is IOException or UnauthorizedAccessException
        or InvalidDataException or NotSupportedException or InvalidOperationException or ArgumentException;

    internal static string Describe(Exception failure) => failure switch
    {
        ArgumentException { ParamName: { } parameter } =>
            failure.Message.Replace($" (Parameter '{parameter}')", "", StringComparison.Ordinal),
        IOException when (failure.HResult & 0xffff) == SharingViolation =>
            "Another program is using the agent profiles. Try again.",
        IOException => "Could not access the files. " + failure.Message,
        UnauthorizedAccessException => "Windows denied access. " + failure.Message,
        _ => failure.Message
    };
}
