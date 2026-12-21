namespace AL.Desktop;

internal static class DesktopDataFolder
{
    // AL_SESSION_INSTANCE isolates test runs in a temporary folder.
    internal static string Resolve(string name, string testFolder, string unavailableMessage, out bool isolated)
    {
        isolated = Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance)
            && instance != Guid.Empty;
        var folder = isolated
            ? Path.Combine(Path.GetTempPath(), testFolder, instance.ToString("N"))
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AL", name);
        if (!Path.IsPathFullyQualified(folder)) throw new InvalidOperationException(unavailableMessage);
        return folder;
    }
}
