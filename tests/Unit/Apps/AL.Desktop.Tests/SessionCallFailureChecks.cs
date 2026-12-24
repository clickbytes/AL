using System.Diagnostics;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;

internal static class SessionCallFailureChecks
{
    internal static async Task RunAsync()
    {
        FailureClassification();
        VerifyWireDescriptions();
        await VerifyUiCommandAsync();
        await SessionReconnectChecks.RunAsync();
    }

    private static void FailureClassification()
    {
        var cancelled = new CancellationToken(canceled: true);
        Check(SessionCallFailure.Classify(new OperationCanceledException(), cancelled) == SessionCallFailureKind.Cancelled,
            "Lifetime cancellation must not start a reconnect.");
        Check(SessionCallFailure.Classify(new OperationCanceledException(), default, cancelled) == SessionCallFailureKind.Cancelled,
            "Request cancellation must not surface a failure.");
        Check(SessionCallFailure.Classify(new OperationCanceledException(), default, cancelled, laneClosed: true) ==
            SessionCallFailureKind.ConnectionLost, "Cancellation during a partial exchange must reconnect the retired lane.");
        Check(SessionCallFailure.Classify(new SessionConnectionException("broken", new TimeoutException()), default) ==
            SessionCallFailureKind.ConnectionLost, "A broken exchange must reconnect.");
        foreach (var local in new Exception[] { new IOException(), new InvalidDataException(), new TimeoutException() })
            Check(SessionCallFailure.Classify(local, default) == SessionCallFailureKind.Report,
                $"{local.GetType().Name} from a file or a check must keep the connection.");
        Check(SessionCallFailure.Classify(new SessionLaneClosedException(), default) == SessionCallFailureKind.ConnectionLost,
            "A closed lane must reconnect.");
        Check(SessionCallFailure.Classify(new SessionProtocolException(SessionErrorCodes.UnknownOp), default) ==
            SessionCallFailureKind.Protocol, "A protocol refusal must keep the connection.");
    }

    private static async Task VerifyUiCommandAsync()
    {
        using var logs = new StringWriter();
        using var listener = new TextWriterTraceListener(logs);
        Trace.Listeners.Add(listener);
        try
        {
            await UiCommand.RunAsync(static () => throw new InvalidOperationException("private terminal text"), "Failing test action");
            Trace.Flush();
            var failure = logs.ToString();
            Check(failure.Contains("Failing test action", StringComparison.Ordinal) &&
                failure.Contains(nameof(InvalidOperationException), StringComparison.Ordinal) &&
                failure.Contains("VerifyUiCommandAsync", StringComparison.Ordinal),
                "The caught exception must include diagnostic context and its stack.");
            Check(!failure.Contains("private terminal text", StringComparison.Ordinal),
                "The exception message must stay out of diagnostics.");
            await UiCommand.RunAsync(static () => throw new OperationCanceledException(), "Cancelled test action");
            Trace.Flush();
            Check(logs.ToString() == failure, "Cancellation must not be reported.");
            Check(SessionFailure.DescribeProtocol("unknown_future_code").Contains(' '),
                "Unrecognized future protocol errors must have safe text.");
        }
        finally { Trace.Listeners.Remove(listener); }
    }

    private static void VerifyWireDescriptions()
    {
        // Freeze the existing v1 strings independently of the production symbols.
        string[] baseline =
        [
            "bad_sequence", "cli_approval_changed", "cli_unavailable", "console_unavailable",
            "cpu_limit_unavailable", "domain_limit", "domain_limit_in_use", "domain_mismatch",
            "extension_active", "extension_capability_denied", "extension_capacity", "extension_changed",
            "extension_drain_failed", "extension_exited", "extension_handshake_failed", "extension_handshake_timeout",
            "extension_outcome_unknown", "extension_permission_denied", "extension_placement_unavailable", "extension_provider_denied",
            "extension_provider_unavailable", "extension_rejected", "extension_restart_backoff", "extension_stale",
            "extension_start_failed", "host_changed", "input_outcome_unknown", "invalid_cli_launch",
            "invalid_cpu_limit", "invalid_cursor", "invalid_domain", "invalid_domain_limit",
            "invalid_epoch", "invalid_extension_request", "invalid_input", "invalid_offset",
            "invalid_session", "invalid_size", "invalid_working_directory", "missing_id",
            "not_attached", "observer", "session_closed", "session_conflict",
            "session_exited", "session_limit", "session_missing", "shell_start_failed",
            "shell_unavailable", "stale_epoch", "unexpected_cli", "unexpected_domain",
            "unexpected_extension", "unexpected_size", "unexpected_text", "unexpected_working_directory",
            "unknown_domain", "unknown_op", "unsupported_shell", "unsupported_version",
            "working_directory_unavailable", "wrong_channel", "wrong_identity",
        ];
        Check(baseline.SequenceEqual(SessionErrorCodes.All, StringComparer.Ordinal),
            "The v1 session protocol codes changed.");
        string[] features =
        [
            "ssh_transport_failure", "extensions_disabled", "cpu_capacity_unavailable",
            "agent_directory_unavailable", "agent_executable_mismatch", "agent_profiles_unreadable", "agent_unavailable",
            "invalid_agent_launch", "unknown_agent_profile", "unsupported_agent", "host_busy", "host_failure",
        ];
        Check(SessionErrorCodes.Extensions.SequenceEqual(features, StringComparer.Ordinal),
            "Feature-specific errors must use the extension inventory without changing v1 error codes.");
        foreach (var code in baseline.Concat(SessionErrorCodes.Extensions))
            Check(SessionFailure.Describe(code) != code, $"A user-facing description is missing for {code}.");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
