using AL.Session.Contracts;

namespace AL.SessionProbe;

/// <summary>Runs fixture scenarios against the published host without a desktop window.</summary>
internal static class LabProbes
{
    internal static async Task<int> RunAsync(string mode, string path)
    {
        if (mode is not ("--cli-probe" or "--extension-probe") ||
            mode == "--extension-probe" && !PreviewFeatures.ExtensionsEnabled) return 2;

        // These scenarios create and close terminals. Never adopt a caller's existing host.
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", Guid.NewGuid().ToString("N"));
        var profile = ProbeProfile.Enter();
        var passed = false;
        try
        {
            string report;
            try
            {
                if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "TerminalFixture.exe")))
                    throw new InvalidOperationException("Missing terminal fixture in the lab bundle.");
                report = mode == "--cli-probe"
                    ? await CliLaunchProbe.RunAsync(profile.CreateFixtureFolder())
                    : await ExtensionProbe.RunAsync();
                passed = true;
            }
            catch (Exception failure) { report = $"FAIL {failure}"; }
            try
            {
                using var output = new StreamWriter(new FileStream(path, FileMode.CreateNew));
                await output.WriteLineAsync(report);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { passed = false; }
            return passed ? 0 : 1;
        }
        finally { profile.Leave(passed); }
    }
}
