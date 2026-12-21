using AL.Extensions;
using AL.Session.Contracts;

namespace AL.SessionHost;

internal static class ExtensionRequestValidation
{
    internal static bool PackageMatches(ExtensionPackage package, ExtensionControl request) =>
        package.ManifestSha256 == request.ManifestSha256 &&
        package.ExecutableSha256 == request.ExecutableSha256;

    internal static bool PermissionsMatch(string[] supplied, IReadOnlyCollection<string> requested,
        out HashSet<string> grants, string? capabilityPermission = null)
    {
        grants = supplied.ToHashSet(StringComparer.Ordinal);
        return (capabilityPermission is null || grants.Contains(capabilityPermission)) &&
            grants.Count == supplied.Length && grants.SetEquals(requested);
    }
}
