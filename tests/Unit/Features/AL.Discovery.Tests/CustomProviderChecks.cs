using AL.Discovery;
using static Fixture;

/// <summary>The executable that the user chose as a shell: by hand only, under the same approval as any CLI.</summary>
internal static class CustomProviderChecks
{
    internal static void Run() => Fixture.Run("al-custom-", root =>
    {
        var executable = Native(Path.Combine(root, "custom.exe"));
        var wrapper = Path.Combine(root, "custom.cmd");
        File.WriteAllText(wrapper, "@echo off\r\n");
        Check(CliDiscovery.Scan([root], [".EXE", ".CMD"]).Count == 0, "Scan never finds a custom executable");

        var chosen = CliDiscovery.ManualCandidate(CliDiscovery.CustomProviderId, executable);
        Check(chosen is { ProviderId: "custom", Source: CliSource.Manual, CanRequestApproval: true }, "manual choice");
        var script = CliDiscovery.ManualCandidate(CliDiscovery.CustomProviderId, wrapper);
        Check(script is { CanRequestApproval: false } && CliDiscovery.PrepareApproval(script, [], []) is null,
            "only native executables can be approved");

        var approved = CliDiscovery.Approve(CliDiscovery.PrepareApproval(chosen, [], [])!, [], []);
        Check(approved is not null && CliDiscovery.IsApproved(approved, [], []), "approval");
        File.AppendAllText(executable, "changed");
        Check(!CliDiscovery.IsApproved(approved, [], []), "a changed file loses its approval");
        Console.WriteLine("PASS custom executable: manual only, native only, identity checked");
    });
}
