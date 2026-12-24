using AL.Session.Contracts;

namespace AL.Desktop;

internal static class SessionFailure
{
    internal static string Describe(string message) => message switch
    {
        SessionErrorCodes.StaleEpoch or SessionErrorCodes.Observer => "Input control changed. Take control to resume.",
        SessionErrorCodes.SessionClosed or SessionErrorCodes.SessionExited or SessionErrorCodes.SessionMissing => "The session has ended.",
        SessionErrorCodes.InputOutcomeUnknown => "Input timed out. Check the screen before typing again.",
        SessionErrorCodes.ConsoleUnavailable => "The console package is missing or damaged. Check the installation.",
        SessionErrorCodes.UnsupportedShell or SessionErrorCodes.ShellUnavailable => "This shell is unavailable.",
        SessionErrorCodes.InvalidWorkingDirectory => "The approved working folder is unavailable.",
        SessionErrorCodes.WorkingDirectoryUnavailable => "The session host cannot start terminals in an approved folder.",
        SessionErrorCodes.ShellStartFailed => "The host could not start this shell.",
        SessionErrorCodes.SessionLimit => "The host has reached its session limit.",
        SessionErrorCodes.DomainLimit => "The selected domain has reached its session limit.",
        SessionErrorCodes.CliUnavailable => "This host does not support CLI launch.",
        SessionErrorCodes.ExtensionProviderUnavailable => "The host could not open this extension provider.",
        SessionErrorCodes.ExtensionsDisabled => "Experimental extensions are disabled.",
        SessionErrorCodes.SshTransportFailure => "The SSH connection ended after a transport failure.",
        SessionErrorCodes.ExtensionProviderDenied => "The package does not declare this session provider.",
        SessionErrorCodes.ExtensionPermissionDenied => "The host did not accept the provider's approved permissions.",
        SessionErrorCodes.ExtensionChanged => "The extension package changed. Register it again before approval.",
        SessionErrorCodes.CliApprovalChanged => "The executable identity or discovery source changed. Review it again.",
        SessionErrorCodes.InvalidCliLaunch => "The executable, arguments, or directory are invalid.",
        SessionErrorCodes.AgentUnavailable => "This session host cannot start agents with a profile.",
        SessionErrorCodes.UnknownAgentProfile => "This agent profile no longer exists.",
        SessionErrorCodes.AgentProfilesUnreadable => "The host could not read the agent profiles.",
        SessionErrorCodes.AgentDirectoryUnavailable => "The profile folder is unavailable.",
        SessionErrorCodes.UnsupportedAgent => "This agent is not supported.",
        SessionErrorCodes.AgentExecutableMismatch => "The executable does not belong to the agent of this profile.",
        SessionErrorCodes.InvalidAgentLaunch => "The agent launch request is invalid.",
        SessionErrorCodes.UnknownDomain => "The selected resource domain is unavailable.",
        SessionErrorCodes.UnknownOp => "This host does not support the requested operation.",
        SessionErrorCodes.NotAttached => "Open the terminal again before repeating the action.",
        SessionErrorCodes.HostBusy => "The session host has reached its limit of open windows and panes. Close one and try again.",
        SessionErrorCodes.HostFailure => "The session host could not confirm this action. Check the terminal before repeating it.",
        SessionErrorCodes.HostChanged => "The saved session owner has changed.",
        SessionErrorCodes.SessionConflict => "The host could not reserve this session. Try again.",
        SessionErrorCodes.CpuCapacityUnavailable => "The host has insufficient CPU capacity for this limit.",
        SessionErrorCodes.CpuLimitUnavailable => "This terminal does not support a CPU limit.",
        SessionErrorCodes.InvalidCpuLimit => "Enter a valid CPU limit.",
        SessionErrorCodes.InvalidDomainLimit => "Enter a valid domain limit.",
        SessionErrorCodes.DomainLimitInUse => "The domain has more running terminals than the requested limit allows.",
        SessionErrorCodes.InvalidDomain or SessionErrorCodes.DomainMismatch => "The selected resource domain is unavailable.",
        SessionErrorCodes.InvalidCursor or SessionErrorCodes.InvalidOffset => "The terminal history position changed. Try again.",
        SessionErrorCodes.InvalidInput => "The terminal could not accept this input.",
        SessionErrorCodes.ExtensionActive => "The extension is already running.",
        SessionErrorCodes.ExtensionCapacity => "The host has reached its extension limit.",
        SessionErrorCodes.ExtensionCapabilityDenied => "The extension capability is unavailable.",
        SessionErrorCodes.ExtensionPlacementUnavailable => "The host cannot start the extension with the requested placement.",
        SessionErrorCodes.ExtensionStale or SessionErrorCodes.ExtensionExited => "The extension is no longer running.",
        SessionErrorCodes.ExtensionRestartBackoff => "Wait before restarting this extension.",
        SessionErrorCodes.ExtensionOutcomeUnknown => "The extension did not confirm the action. Check its state before repeating it.",
        SessionErrorCodes.ExtensionDrainFailed => "The host could not confirm that the extension stopped.",
        SessionErrorCodes.ExtensionHandshakeFailed or SessionErrorCodes.ExtensionHandshakeTimeout or
            SessionErrorCodes.ExtensionStartFailed => "The host could not start the extension.",
        SessionErrorCodes.InvalidExtensionRequest or SessionErrorCodes.UnexpectedExtension or
            SessionErrorCodes.ExtensionRejected => "The host rejected the extension request.",
        SessionErrorCodes.UnsupportedVersion => "This version of the session host is incompatible.",
        SessionErrorCodes.InvalidSize or SessionErrorCodes.UnexpectedSize => "The host rejected the requested terminal size.",
        SessionErrorCodes.UnexpectedCli or SessionErrorCodes.UnexpectedDomain or SessionErrorCodes.UnexpectedText or
            SessionErrorCodes.UnexpectedWorkingDirectory or SessionErrorCodes.InvalidSession or SessionErrorCodes.InvalidEpoch
            => "The host rejected the session request.",
        SessionErrorCodes.BadSequence or SessionErrorCodes.MissingId or SessionErrorCodes.WrongChannel or
            SessionErrorCodes.WrongIdentity => "The host could not verify the session request.",
        _ => message
    };

    internal static string DescribeProtocol(string code)
    {
        var description = Describe(code);
        return description == code ? "The session host rejected the request." : description;
    }
}
