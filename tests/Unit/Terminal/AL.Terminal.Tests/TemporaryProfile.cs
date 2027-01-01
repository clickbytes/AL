/// <summary>
/// PSReadLine stores each typed line, before the line runs, in a file under the profile folder. The shells of the tests
/// get a temporary profile folder, so nothing reaches the history of the person who runs them. Every child inherits it.
/// Enter it only around such shells: it also moves the known folders of this process, where tools are looked up.
/// </summary>
internal sealed class TemporaryProfile
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("al-profile-");
    private readonly string? userProfile = Environment.GetEnvironmentVariable("USERPROFILE");
    private readonly string? appData = Environment.GetEnvironmentVariable("APPDATA");

    private TemporaryProfile() { }

    internal static TemporaryProfile Enter()
    {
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
            catch (Exception failure) when (attempt < 50 && failure is IOException or UnauthorizedAccessException)
            { Thread.Sleep(100); }
        }
        Environment.SetEnvironmentVariable("USERPROFILE", userProfile);
        Environment.SetEnvironmentVariable("APPDATA", appData);
        if (line is not null) Console.WriteLine("PASS the shells of the test keep their history in a temporary profile");
    }
}
