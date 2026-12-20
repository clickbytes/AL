namespace AL.Desktop;

internal static class DesktopDataFolder
{
    internal static string Resolve(string folderName, string? isolatedRoot, string unavailableMessage)
    {
        var instance = Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var value)
            ? value
            : Guid.Empty;
        return Resolve(folderName, isolatedRoot, instance, unavailableMessage);
    }

    internal static string Resolve(string folderName, string? isolatedRoot, Guid instance, string unavailableMessage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderName);
        var folder = isolatedRoot is not null && instance != Guid.Empty
            ? Path.Combine(Path.GetTempPath(), isolatedRoot, instance.ToString("N"))
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AL", folderName);
        if (!Path.IsPathFullyQualified(folder)) throw new InvalidOperationException(unavailableMessage);
        return folder;
    }
}
