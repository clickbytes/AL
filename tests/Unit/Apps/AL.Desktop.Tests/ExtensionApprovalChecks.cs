using AL.Desktop;
using AL.Extensions;
using static Same;

internal static class ExtensionApprovalChecks
{
    internal static void Run()
    {
        var package = new ExtensionPackage("fixture",
            new ExtensionRegistration("fixture", "Fixture", new Version(1, 0), "win-x64", "fixture.exe", 1, 0,
                ExtensionPlacementKind.SharedWorker, false, new ExtensionLimits(250, 67108864, 1),
                [new("fixture.provider", ExtensionCapabilityKind.SessionProvider, null, null, "workspace.read", ExtensionAiExposure.Hidden),
                 new("fixture.missing-permission", ExtensionCapabilityKind.SessionProvider, null, null, null, ExtensionAiExposure.Hidden),
                 new("fixture.operation", ExtensionCapabilityKind.Command, "fixture.operation@1", null, null, ExtensionAiExposure.Hidden)],
                ["workspace.read"]), "manifest-digest", "executable-digest");
        var grants = new HashSet<string>(StringComparer.Ordinal) { "workspace.read" };
        var providerRequest = ExtensionHostService.Approve(package, grants, "fixture.provider");
        Equal("fixture.provider", providerRequest.CapabilityId);
        Equal(package.Root, providerRequest.PackageRoot);
        Equal(package.ManifestSha256, providerRequest.ManifestSha256);
        Equal(package.ExecutableSha256, providerRequest.ExecutableSha256);
        Equal(true, grants.SetEquals(providerRequest.Permissions!));
        Equal<Guid?>(null, providerRequest.Generation);
        Equal<byte[]?>(null, providerRequest.Payload);
        foreach (var (provider, permissions) in new[]
        {
            ("fixture.operation", grants),
            ("fixture.missing", grants),
            ("fixture.missing-permission", grants),
            ("fixture.provider", new HashSet<string>(StringComparer.Ordinal))
        })
        {
            try
            {
                ExtensionHostService.Approve(package, permissions, provider);
                throw new Exception($"Invalid provider approval accepted for {provider}.");
            }
            catch (InvalidOperationException) { }
        }
    }
}
