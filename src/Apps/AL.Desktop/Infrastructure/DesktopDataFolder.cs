namespace AL.Desktop;

internal static class DesktopDataFolder
{
    /// <summary>The id in AL_SESSION_INSTANCE, which isolates test runs. Empty without one.</summary>
    internal static Guid Instance =>
        Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance)
            ? instance : Guid.Empty;

    /// <summary>The folder that holds the folders of every store of this process.</summary>
    internal static string Root => Instance == Guid.Empty
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AL")
        : Path.GetTempPath();

    // AL_SESSION_INSTANCE isolates test runs in a temporary folder.
    internal static string Resolve(string name, string testFolder, string unavailableMessage, out bool isolated)
    {
        var instance = Instance;
        isolated = instance != Guid.Empty;
        var folder = isolated ? Path.Combine(Root, testFolder, instance.ToString("N")) : Path.Combine(Root, name);
        if (!Path.IsPathFullyQualified(folder)) throw new InvalidOperationException(unavailableMessage);
        return folder;
    }
}
