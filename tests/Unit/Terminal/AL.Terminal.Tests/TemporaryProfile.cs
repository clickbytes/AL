/// <summary>
/// PSReadLine stores each typed line, before the line runs, in a file under the profile folder. The shells of the tests
/// get a temporary profile folder, so nothing reaches the history of the person who runs them. Every child inherits it.
/// Enter it only around such shells: it also moves the known folders of this process, where tools are looked up.
/// </summary>
internal sealed class TemporaryProfile
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("al-profile-");
    // The values of the person, read before the first profile replaces them.
    private static readonly string? UserProfile = Environment.GetEnvironmentVariable("USERPROFILE");
    private static readonly string? AppData = Environment.GetEnvironmentVariable("APPDATA");

    private TemporaryProfile() { }

    internal static TemporaryProfile Enter()
    {
        _ = (UserProfile, AppData);
        var profile = new TemporaryProfile();
        var roaming = profile.root.CreateSubdirectory(Path.Combine("AppData", "Roaming"));
        Environment.SetEnvironmentVariable("USERPROFILE", profile.root.FullName);
        Environment.SetEnvironmentVariable("APPDATA", roaming.FullName);
        Console.WriteLine($"Shell profile for this run, removed after a pass: {profile.root.FullName}");
        return profile;
    }

    /// <summary>
    /// Requires the typed <paramref name="line"/> in the history of this profile, then removes the folder and restores
    /// the environment. Null when no line editor loads in these shells, so that nothing is stored anywhere.
    /// </summary>
    internal void Leave(string? line)
    {
        var history = Path.Combine(root.FullName, @"AppData\Roaming\Microsoft\Windows\PowerShell\PSReadLine\ConsoleHost_history.txt");
        if (line is not null && (!File.Exists(history) || !File.ReadAllText(history).Contains(line, StringComparison.Ordinal)))
            throw new InvalidOperationException("The shells of the test did not keep their history in the temporary profile.");
        // A closed job can release a file a moment later.
        for (var attempt = 0; ; attempt++)
        {
            try { root.Delete(recursive: true); break; }
            catch (Exception failure) when (attempt < CheckLimits.Hang.TotalSeconds * 10 && failure is IOException or UnauthorizedAccessException)
            { Thread.Sleep(100); }
        }
        Restore();
        if (line is not null) Console.WriteLine("PASS the shells of the test keep their history in a temporary profile");
    }

    /// <summary>For a check that failed: its folder stays, the variables of the process return.</summary>
    internal static void Restore()
    {
        Environment.SetEnvironmentVariable("USERPROFILE", UserProfile);
        Environment.SetEnvironmentVariable("APPDATA", AppData);
    }
}
