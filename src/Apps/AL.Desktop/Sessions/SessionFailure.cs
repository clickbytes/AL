namespace AL.Desktop;

internal static class SessionFailure
{
    internal static string Describe(string message) => message switch
    {
        "stale_epoch" or "observer" => "Input control changed. Take control to resume.",
        "session_closed" or "session_exited" or "session_missing" => "The session has ended.",
        "input_outcome_unknown" => "Input timed out. Check the screen before typing again.",
        "console_unavailable" => "The console package is missing or damaged. Check the installation.",
        "unsupported_shell" or "shell_unavailable" => "This shell is unavailable.",
        "invalid_working_directory" => "The approved working folder is unavailable.",
        "working_directory_unavailable" => "The session host cannot start terminals in an approved folder.",
        "shell_start_failed" => "The host could not start this shell.",
        "session_limit" => "The host has reached its session limit.",
        "domain_limit" => "The selected domain has reached its session limit.",
        "cli_unavailable" => "This host does not support CLI launch.",
        "extension_provider_unavailable" => "The host could not open this extension provider.",
        "extension_provider_denied" => "The package does not declare this session provider.",
        "extension_permission_denied" => "The host did not accept the provider's approved permissions.",
        "extension_changed" => "The extension package changed. Register it again before approval.",
        "cli_approval_changed" => "The executable identity or discovery source changed. Review it again.",
        "invalid_cli_launch" => "The executable, arguments, or directory are invalid.",
        "unknown_domain" => "The selected resource domain is unavailable.",
        "unknown_op" => "This host does not support the requested operation.",
        _ => message
    };
}
