namespace AL.Session.Contracts;

public static class PreviewFeatures
{
    public const string ExtensionsEnvironmentVariable = "AL_ENABLE_EXPERIMENTAL_EXTENSIONS";

    public static bool ExtensionsEnabled =>
        string.Equals(Environment.GetEnvironmentVariable(ExtensionsEnvironmentVariable), "1", StringComparison.Ordinal);
}
