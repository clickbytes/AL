namespace AL.FailureLog;

/// <summary>The folder where Desktop and SessionHost keep their failure logs.</summary>
public static class FailureLogLocation
{
    public const string Desktop = "desktop.log";
    public const string SessionHost = "host.log";

    /// <summary>
    /// The folder of the current user. A test instance, marked by <c>AL_SESSION_INSTANCE</c>, gets its own folder in
    /// the temporary folder.
    /// </summary>
    public static string Folder() =>
        Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) && instance != Guid.Empty
            ? Path.Combine(Path.GetTempPath(), "AL-log-tests", instance.ToString("N"))
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AL", "Logs");
}
