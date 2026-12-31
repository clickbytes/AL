using System.Diagnostics;
using System.Text;

namespace AL.Agents;

/// <summary>One command of an agent CLI that AL runs for itself, beside the terminals.</summary>
/// <param name="Input">What the command reads. A line protocol keeps stdin open. A single request ends with EOF.</param>
/// <param name="IsLast">True for the line that completes the answer. Null waits for the end of the command.</param>
internal sealed record AgentCommand(IReadOnlyList<string> Arguments, string? Input = null, Func<string, bool>? IsLast = null,
    int MaximumCharacters = 64 * 1024, string? IsolatedDirectory = null);

/// <param name="Result">Null when there was no complete answer. <paramref name="Failure"/> then says why.</param>
internal sealed record AgentCommandOutcome(AgentCommandResult? Result, AgentStatusFailure Failure = AgentStatusFailure.None);

/// <summary>Runs a command of one account: no window, no shell, bounded output and time.</summary>
internal static class AgentCommandRunner
{
    private static readonly TimeSpan EndGrace = TimeSpan.FromSeconds(5);

    /// <param name="executable">The full path of a native executable that the user approved.</param>
    /// <exception cref="OperationCanceledException">The started processes have then been ended.</exception>
    internal static async Task<AgentCommandOutcome> RunAsync(IAgentAdapter adapter, AgentAccount account, string executable,
        AgentCommand command, TimeSpan timeLimit, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        Process? process;
        try { process = Start(adapter, account, executable, command); }
        catch (Exception) { process = null; }
        if (process is null) return new(null, AgentStatusFailure.NotStarted);

        using (process)
        using (var tree = ProcessTree.Of(process))
        using (var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
        {
            var overflow = false;
            void Overflow()
            {
                overflow = true;
                stop.Cancel();
            }

            Task? finished = null;
            try
            {
                stop.CancelAfter(timeLimit);
                var answered = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                var output = ReadAsync(process.StandardOutput, command, Overflow, answered);
                var error = ReadAsync(process.StandardError, command, Overflow, null);
                finished = Task.WhenAll(output, error, process.WaitForExitAsync(CancellationToken.None));
                if (command.Input is null) process.StandardInput.Close();
                else
                {
                    await process.StandardInput.WriteAsync(command.Input.AsMemory(), stop.Token).ConfigureAwait(false);
                    await process.StandardInput.FlushAsync(stop.Token).ConfigureAwait(false);
                    if (command.IsLast is null) process.StandardInput.Close();
                }
                await (await Task.WhenAny(finished, answered.Task).WaitAsync(stop.Token).ConfigureAwait(false)).ConfigureAwait(false);
                cancellation.ThrowIfCancellationRequested();
                if (overflow) return new(null, AgentStatusFailure.TooMuchOutput);
                return answered.Task.IsCompletedSuccessfully
                    ? new(new AgentCommandResult(0, await answered.Task.ConfigureAwait(false), ""))
                    : new(new AgentCommandResult(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false)));
            }
            catch (Exception)
            {
                cancellation.ThrowIfCancellationRequested();
                return new(null, overflow ? AgentStatusFailure.TooMuchOutput
                    : stop.IsCancellationRequested ? AgentStatusFailure.TimedOut : AgentStatusFailure.UnexpectedOutput);
            }
            finally
            {
                // Also after an answer: a helper that the command left behind carries the account.
                tree.End();
                // A pipe read cannot be cancelled: it ends when every process that holds the pipe has ended.
                if (finished is { IsCompletedSuccessfully: false })
                    await finished.WaitAsync(EndGrace).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private static Process? Start(IAgentAdapter adapter, AgentAccount account, string executable, AgentCommand command)
    {
        // A wrapper would run through the command shell, and a relative name would be searched for.
        if (account is not ConfigDirectoryAccount profile || !AgentProfileDirectory.IsAvailable(profile.Directory) ||
            !Path.IsPathFullyQualified(executable) ||
            !Path.GetExtension(executable).Equals(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true,
            // Project settings in an inherited working directory must not take part.
            WorkingDirectory = command.IsolatedDirectory ?? profile.Directory,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = utf8, StandardOutputEncoding = utf8, StandardErrorEncoding = utf8
        };
        foreach (var argument in command.Arguments) start.ArgumentList.Add(argument);
        if (command.IsolatedDirectory is { } isolated) RestrictEnvironment(start.Environment, isolated);
        var environment = adapter.EnvironmentFor(account)
            .ApplyTo(start.Environment.Select(pair => KeyValuePair.Create(pair.Key, pair.Value ?? "")));
        start.Environment.Clear();
        foreach (var (name, value) in environment) start.Environment[name] = value;
        return Process.Start(start);
    }

    // Do not inherit provider URLs, tokens, tools, debug logs or a parent agent session.
    // The adapter still sets the selected account directory after this step.
    private static void RestrictEnvironment(IDictionary<string, string?> environment, string directory)
    {
        environment.Clear();
        foreach (var name in new[] { "SystemRoot", "WINDIR", "USERPROFILE", "APPDATA", "LOCALAPPDATA",
                     "ProgramFiles", "ProgramFiles(x86)", "ProgramData", "USERNAME", "PROCESSOR_ARCHITECTURE" })
            if (Environment.GetEnvironmentVariable(name) is { } value) environment[name] = value;
        environment["PATH"] = Environment.SystemDirectory;
        environment["TMP"] = environment["TEMP"] = directory;
    }

    /// <param name="answered">Gets the line that completes the answer, for a command that keeps running after it.</param>
    private static async Task<string> ReadAsync(StreamReader stream, AgentCommand command, Action overflow,
        TaskCompletionSource<string>? answered)
    {
        var text = new StringBuilder();
        var buffer = new char[4096];
        var full = false;
        var line = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer).ConfigureAwait(false)) > 0)
        {
            if (full) continue;
            if (text.Length + read > command.MaximumCharacters)
            {
                full = true;
                overflow();
                continue;
            }
            text.Append(buffer, 0, read);
            if (answered is null || command.IsLast is not { } isLast || buffer.AsSpan(0, read).IndexOf('\n') < 0) continue;
            var received = text.ToString();
            for (int end; (end = received.IndexOf('\n', line)) >= 0; line = end + 1)
                if (isLast(received[line..end])) answered.TrySetResult(received[line..end]);
        }
        return text.ToString();
    }
}
