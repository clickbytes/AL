using System.ComponentModel;
using AL.Extensions;
using AL.Session.Contracts;

namespace AL.SessionHost;

internal sealed partial class SessionDirectory
{
    private async Task<(ITerminalSession? Terminal, string? Error)> StartExtensionSessionAsync(
        ExtensionControl request, int columns, int rows, CancellationToken token)
    {
        if (extensionProvider is null) return (null, SessionErrorCodes.ExtensionProviderUnavailable);
        ExtensionPackage.PackageLease approved;
        try { approved = ExtensionPackage.Open(request.PackageRoot!); }
        catch (Exception failure) when (failure is IOException or InvalidDataException or FormatException or
            UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return (null, SessionErrorCodes.ExtensionChanged);
        }

        using (approved)
        {
            var package = approved.Package;
            if (package.ManifestSha256 != request.ManifestSha256 || package.ExecutableSha256 != request.ExecutableSha256)
                return (null, SessionErrorCodes.ExtensionChanged);
            var registration = package.Registration;
            var capability = registration.Capabilities.SingleOrDefault(item =>
                item.Id == request.CapabilityId && item.Kind == ExtensionCapabilityKind.SessionProvider);
            if (capability is null) return (null, SessionErrorCodes.ExtensionProviderDenied);

            var consent = request.Permissions!;
            var grants = consent.ToHashSet(StringComparer.Ordinal);
            if (capability.Permission is not { } permission || !grants.Contains(permission) ||
                grants.Count != consent.Length || !grants.SetEquals(registration.RequestedPermissions))
                return (null, SessionErrorCodes.ExtensionPermissionDenied);

            token.ThrowIfCancellationRequested();
            var limits = registration.RequestedLimits;
            try
            {
                var terminal = await extensionProvider.StartExtensionSessionAsync(registration.ExecutablePath, capability.Id,
                    package.Root, limits.CpuBasisPoints, limits.MemoryBytes, limits.Processes, columns, rows, token);
                return (terminal, null);
            }
            catch (Exception failure) when (failure is IOException or InvalidDataException or
                Win32Exception or InvalidOperationException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return (null, SessionErrorCodes.ExtensionProviderUnavailable);
            }
        }
    }
}
