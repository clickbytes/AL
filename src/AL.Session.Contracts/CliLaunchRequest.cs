namespace AL.Session.Contracts;

public sealed record CliLaunchRequest(string ProviderId, string Executable, bool FromPath, int? PathIndex,
    int? ExtensionIndex, long FileSize, DateTime FileWriteUtc, string Sha256, string[] Arguments,
    string WorkingDirectory);
