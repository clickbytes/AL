namespace AL.Session.Contracts;

// Stable v1 reply codes and client-side guards reported through the same error handling.
public static class SessionErrorCodes
{
    public const string AgentDirectoryUnavailable = "agent_directory_unavailable";
    public const string AgentExecutableMismatch = "agent_executable_mismatch";
    public const string AgentProfilesUnreadable = "agent_profiles_unreadable";
    public const string AgentUnavailable = "agent_unavailable";
    public const string BadSequence = "bad_sequence";
    public const string CliApprovalChanged = "cli_approval_changed";
    public const string CliUnavailable = "cli_unavailable";
    public const string ConsoleUnavailable = "console_unavailable";
    public const string CpuCapacityUnavailable = "cpu_capacity_unavailable";
    public const string CpuLimitUnavailable = "cpu_limit_unavailable";
    public const string DomainLimit = "domain_limit";
    public const string DomainLimitInUse = "domain_limit_in_use";
    public const string DomainMismatch = "domain_mismatch";
    public const string ExtensionActive = "extension_active";
    public const string ExtensionCapabilityDenied = "extension_capability_denied";
    public const string ExtensionCapacity = "extension_capacity";
    public const string ExtensionChanged = "extension_changed";
    public const string ExtensionDrainFailed = "extension_drain_failed";
    public const string ExtensionExited = "extension_exited";
    public const string ExtensionHandshakeFailed = "extension_handshake_failed";
    public const string ExtensionHandshakeTimeout = "extension_handshake_timeout";
    public const string ExtensionOutcomeUnknown = "extension_outcome_unknown";
    public const string ExtensionPermissionDenied = "extension_permission_denied";
    public const string ExtensionPlacementUnavailable = "extension_placement_unavailable";
    public const string ExtensionProviderDenied = "extension_provider_denied";
    public const string ExtensionProviderUnavailable = "extension_provider_unavailable";
    public const string ExtensionRejected = "extension_rejected";
    public const string ExtensionRestartBackoff = "extension_restart_backoff";
    public const string ExtensionStale = "extension_stale";
    public const string ExtensionStartFailed = "extension_start_failed";
    public const string ExtensionsDisabled = "extensions_disabled";
    /// <summary>The host accepts no more clients. Nothing was done.</summary>
    public const string HostBusy = "host_busy";
    public const string HostChanged = "host_changed";
    /// <summary>The host failed while it handled the request. The outcome is unknown.</summary>
    public const string HostFailure = "host_failure";
    public const string InputOutcomeUnknown = "input_outcome_unknown";
    public const string InvalidAgentLaunch = "invalid_agent_launch";
    public const string InvalidCliLaunch = "invalid_cli_launch";
    public const string InvalidCpuLimit = "invalid_cpu_limit";
    public const string InvalidCursor = "invalid_cursor";
    public const string InvalidDomain = "invalid_domain";
    public const string InvalidDomainLimit = "invalid_domain_limit";
    public const string InvalidEpoch = "invalid_epoch";
    public const string InvalidExtensionRequest = "invalid_extension_request";
    public const string InvalidInput = "invalid_input";
    public const string InvalidOffset = "invalid_offset";
    public const string InvalidSession = "invalid_session";
    public const string InvalidSize = "invalid_size";
    public const string InvalidWorkingDirectory = "invalid_working_directory";
    public const string MissingId = "missing_id";
    public const string NotAttached = "not_attached";
    public const string Observer = "observer";
    public const string SessionClosed = "session_closed";
    public const string SessionConflict = "session_conflict";
    public const string SessionExited = "session_exited";
    public const string SshTransportFailure = "ssh_transport_failure";
    public const string SessionLimit = "session_limit";
    public const string SessionMissing = "session_missing";
    public const string ShellStartFailed = "shell_start_failed";
    public const string ShellUnavailable = "shell_unavailable";
    public const string StaleEpoch = "stale_epoch";
    public const string UnexpectedCli = "unexpected_cli";
    public const string UnexpectedDomain = "unexpected_domain";
    public const string UnexpectedExtension = "unexpected_extension";
    public const string UnexpectedSize = "unexpected_size";
    public const string UnexpectedText = "unexpected_text";
    public const string UnexpectedWorkingDirectory = "unexpected_working_directory";
    public const string UnknownAgentProfile = "unknown_agent_profile";
    public const string UnknownDomain = "unknown_domain";
    public const string UnknownOp = "unknown_op";
    public const string UnsupportedAgent = "unsupported_agent";
    public const string UnsupportedShell = "unsupported_shell";
    public const string UnsupportedVersion = "unsupported_version";
    public const string WorkingDirectoryUnavailable = "working_directory_unavailable";
    public const string WrongChannel = "wrong_channel";
    public const string WrongIdentity = "wrong_identity";

    public static IReadOnlyList<string> All { get; } = Array.AsReadOnly<string>(
    [
        BadSequence,
        CliApprovalChanged,
        CliUnavailable,
        ConsoleUnavailable,
        CpuLimitUnavailable,
        DomainLimit,
        DomainLimitInUse,
        DomainMismatch,
        ExtensionActive,
        ExtensionCapabilityDenied,
        ExtensionCapacity,
        ExtensionChanged,
        ExtensionDrainFailed,
        ExtensionExited,
        ExtensionHandshakeFailed,
        ExtensionHandshakeTimeout,
        ExtensionOutcomeUnknown,
        ExtensionPermissionDenied,
        ExtensionPlacementUnavailable,
        ExtensionProviderDenied,
        ExtensionProviderUnavailable,
        ExtensionRejected,
        ExtensionRestartBackoff,
        ExtensionStale,
        ExtensionStartFailed,
        HostChanged,
        InputOutcomeUnknown,
        InvalidCliLaunch,
        InvalidCpuLimit,
        InvalidCursor,
        InvalidDomain,
        InvalidDomainLimit,
        InvalidEpoch,
        InvalidExtensionRequest,
        InvalidInput,
        InvalidOffset,
        InvalidSession,
        InvalidSize,
        InvalidWorkingDirectory,
        MissingId,
        NotAttached,
        Observer,
        SessionClosed,
        SessionConflict,
        SessionExited,
        SessionLimit,
        SessionMissing,
        ShellStartFailed,
        ShellUnavailable,
        StaleEpoch,
        UnexpectedCli,
        UnexpectedDomain,
        UnexpectedExtension,
        UnexpectedSize,
        UnexpectedText,
        UnexpectedWorkingDirectory,
        UnknownDomain,
        UnknownOp,
        UnsupportedShell,
        UnsupportedVersion,
        WorkingDirectoryUnavailable,
        WrongChannel,
        WrongIdentity,
    ]);

    // Feature-specific v1 extensions do not change the frozen core error inventory.
    public static IReadOnlyList<string> Extensions { get; } =
        Array.AsReadOnly<string>([SshTransportFailure, ExtensionsDisabled, CpuCapacityUnavailable,
            AgentDirectoryUnavailable, AgentExecutableMismatch, AgentProfilesUnreadable, AgentUnavailable,
            InvalidAgentLaunch, UnknownAgentProfile, UnsupportedAgent, HostBusy, HostFailure]);
}
