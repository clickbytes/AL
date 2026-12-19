using AL.Discovery;
using AL.Session.Contracts;

namespace AL.Desktop;

internal static class SessionLaunchRequests
{
    internal static CliLaunchRequest Cli(CliApproval approval, string[] arguments, string workingDirectory)
    {
        var candidate = approval.Candidate;
        var identity = approval.Identity;
        return new CliLaunchRequest(candidate.ProviderId, candidate.FullPath, candidate.Source == CliSource.Path,
            candidate.PathIndex, candidate.ExtensionIndex, identity.Size, identity.LastWriteUtc, identity.Sha256,
            arguments, workingDirectory);
    }
}
