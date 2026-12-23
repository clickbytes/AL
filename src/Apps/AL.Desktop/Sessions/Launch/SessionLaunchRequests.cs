using AL.Discovery;
using AL.Session.Contracts;

namespace AL.Desktop;

internal static class SessionLaunchRequests
{
    /// <summary>The approved executable of an agent. The host chooses its arguments.</summary>
    internal static CliLaunchRequest Agent(CliApproval approval, string workingDirectory) =>
        Cli(approval, [], workingDirectory);

    internal static CliLaunchRequest Cli(CliApproval approval, string[] arguments, string workingDirectory)
    {
        var candidate = approval.Candidate;
        var identity = approval.Identity;
        return new CliLaunchRequest(candidate.ProviderId, candidate.FullPath, candidate.Source == CliSource.Path,
            candidate.PathIndex, candidate.ExtensionIndex, identity.Size, identity.LastWriteUtc, identity.Sha256,
            arguments, workingDirectory);
    }
}
