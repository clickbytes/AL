using System.ComponentModel;
using AL.Extensions;
using AL.Session.Contracts;

namespace AL.SessionHost;

internal sealed partial class SessionDirectory
{
    private async Task<(ITerminalSession? Terminal, string? Error)> StartExtensionSessionAsync(
        ExtensionControl request, int columns, int rows, int scrollbackLines, CancellationToken token)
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
            if (!ExtensionRequestValidation.PackageMatches(package, request))
                return (null, SessionErrorCodes.ExtensionChanged);
            var registration = package.Registration;
            var capability = registration.Capabilities.SingleOrDefault(item =>
                item.Id == request.CapabilityId && item.Kind == ExtensionCapabilityKind.SessionProvider);
            if (capability is null) return (null, SessionErrorCodes.ExtensionProviderDenied);

            var consent = request.Permissions!;
            if (capability.Permission is not { } permission ||
                !ExtensionRequestValidation.PermissionsMatch(consent, registration.RequestedPermissions,
                    out _, permission))
                return (null, SessionErrorCodes.ExtensionPermissionDenied);

            token.ThrowIfCancellationRequested();
            var limits = registration.RequestedLimits;
            try
            {
                var terminal = await extensionProvider.StartExtensionSessionAsync(registration.ExecutablePath, capability.Id,
                    package.Root, limits.CpuBasisPoints, limits.MemoryBytes, limits.Processes, columns, rows, token,
                    scrollbackLines);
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
