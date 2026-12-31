namespace AL.Agents;

/// <summary>One noninteractive question with an existing CLI login. Only the prompt goes over stdin.</summary>
public static class AgentAnswerCommand
{
    // These are restrictions supported by the CLIs, not an OS isolation boundary.
    // Unknown options must fail the invocation. Never retry a less restricted variant.
    public static bool ValidModel(string? model) =>
        model is "" || model is { Length: > 0 and <= 96 } && char.IsAsciiLetterOrDigit(model[0]) &&
        model.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    public static string[] Arguments(string adapterId, string model)
    {
        if (!ValidModel(model)) throw new ArgumentException("Invalid model name.", nameof(model));
        string[] selected = model.Length == 0 ? [] : ["--model", model];
        return adapterId switch
        {
            "codex" =>
            [
                "--no-daemon", "--ask-for-approval", "never", "exec", "--ephemeral", "--json",
                "--ignore-user-config", "--ignore-rules", "--no-read-memories", "--no-subagents",
                "--web-search", "disabled", "--sandbox", "read-only", "--skip-git-repo-check",
                "-c", "project_doc_max_bytes=0", "-c", "mcp_servers={}",
                "--disable", "hooks", "--disable", "apps", "--disable", "plugins",
                "--disable", "shell_tool", "--disable", "shell_snapshot", "--disable", "unified_exec",
                "--disable", "view_image", "--disable", "image_generation", "--disable", "browser_use",
                "--disable", "computer_use", "--disable", "multi_agent", "--disable", "multi_agent_v2",
                .. selected, "-"
            ],
            "claude" =>
            [
                "--print", "--safe-mode", "--restricted", "--no-session-persistence", "--tools", "",
                "--strict-mcp-config", "--disable-slash-commands", "--no-chrome",
                "--permission-mode", "dontAsk", "--permission-prompts", "none", "--output-format", "json",
                .. selected
            ],
            _ => throw new NotSupportedException("Unsupported answer provider.")
        };
    }

    /// <summary>Returns only bounded stdout of a successful run. Diagnostic output can contain private details.</summary>
    public static async Task<string?> RunAsync(IAgentAdapter adapter, AgentAccount account, string executable,
        string model, string request, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(request.Length, 32 * 1024);
        var arguments = Arguments(adapter.Id, model);
        var folder = Directory.CreateTempSubdirectory("al-ask-");
        try
        {
            var command = new AgentCommand(arguments, request, IsolatedDirectory: folder.FullName);
            var outcome = await AgentCommandRunner.RunAsync(adapter, account, executable, command,
                TimeSpan.FromSeconds(60), cancellation).ConfigureAwait(false);
            if (outcome.Failure == AgentStatusFailure.TimedOut) throw new TimeoutException();
            return outcome.Result is { ExitCode: 0 } result ? result.Output : null;
        }
        finally
        {
            try { folder.Delete(recursive: true); }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
        }
    }
}
