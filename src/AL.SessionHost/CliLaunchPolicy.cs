using AL.Discovery;
using AL.Session.Contracts;

namespace AL.SessionHost;

internal static class CliLaunchPolicy
{
    internal static bool ValidShape(CliLaunchRequest? request) =>
        request is
        {
            ProviderId.Length: > 0 and <= 24, Executable.Length: > 0 and <= 4096,
            WorkingDirectory.Length: > 0 and <= 4096, Sha256.Length: 64,
            FileSize: >= 68 and <= 1073741824, Arguments.Length: <= 48
        } &&
        request.Executable.IndexOf('\0') < 0 && request.WorkingDirectory.IndexOf('\0') < 0 &&
        request.Sha256.All(char.IsAsciiHexDigit) &&
        request.Arguments.All(arg => arg is not null && arg.Length <= 2048 && arg.IndexOf('\0') < 0) &&
        request.Arguments.Sum(arg => arg.Length) <= 8192 &&
        (request.FromPath ? request.PathIndex >= 0 && request.ExtensionIndex >= 0 :
            request.PathIndex is null && request.ExtensionIndex is null);

    internal static FileStream? OpenApprovedExecutable(CliLaunchRequest request)
    {
        var path = Environment.GetEnvironmentVariable("PATH")?.Split(Path.PathSeparator) ?? [];
        var extensions = Environment.GetEnvironmentVariable("PATHEXT")?.Split(Path.PathSeparator) ?? [".EXE"];
        var candidate = request.FromPath
            ? CliDiscovery.Scan(path, extensions).FirstOrDefault(candidate => candidate.ProviderId == request.ProviderId &&
                candidate.FullPath == request.Executable && candidate.PathIndex == request.PathIndex &&
                candidate.ExtensionIndex == request.ExtensionIndex)
            : CliDiscovery.ManualCandidate(request.ProviderId, request.Executable);
        if (candidate is not { CanRequestApproval: true } || candidate.FullPath != request.Executable)
            return null;

        FileStream? guard = null;
        try
        {
            guard = new FileStream(candidate.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var expected = new CliFileIdentity(request.FileSize, request.FileWriteUtc, request.Sha256);
            if (!CliDiscovery.IsApproved(new CliApproval(candidate, expected), path, extensions))
                return null;
            var approved = guard;
            guard = null;
            return approved;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
        finally { guard?.Dispose(); }
    }
}
