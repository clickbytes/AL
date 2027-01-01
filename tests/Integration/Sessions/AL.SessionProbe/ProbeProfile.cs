namespace AL.SessionProbe;

/// <summary>
/// PSReadLine keeps the typed lines under the profile folder. A host that this probe starts inherits the environment,
/// so its shells write there and not to the history of the person who runs the probe.
/// </summary>
internal sealed class ProbeProfile
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("al-probe-profile-");

    private ProbeProfile() { }

    internal DirectoryInfo CreateFixtureFolder() => root.CreateSubdirectory("cli probe cwd");

    internal static ProbeProfile Enter()
    {
        var profile = new ProbeProfile();
        var roaming = profile.root.CreateSubdirectory(Path.Combine("AppData", "Roaming"));
        Environment.SetEnvironmentVariable("USERPROFILE", profile.root.FullName);
        Environment.SetEnvironmentVariable("APPDATA", roaming.FullName);
        return profile;
    }

    internal void Leave(bool passed)
    {
        if (passed && Environment.GetEnvironmentVariable("AL_KEEP_TEST_TEMP") is null)
        {
            // A shell of the host can hold a file for a moment.
            for (var attempt = 0; attempt < 50; attempt++)
            {
                try { root.Delete(recursive: true); return; }
                catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { Thread.Sleep(100); }
            }
        }
        Console.Error.WriteLine($"Retained shell profile: {root.FullName}");
    }
}
