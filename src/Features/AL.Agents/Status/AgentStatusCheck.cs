using System.Diagnostics;
using System.Text;

namespace AL.Agents;

public enum AgentStatusFailure { None, NotStarted, TimedOut, TooMuchOutput, UnexpectedOutput }

/// <summary>What a status command said. It carries none of the output, which can contain an email address.</summary>
public sealed record AgentStatusResult(AgentSignInState State, AgentStatusFailure Failure = AgentStatusFailure.None);

/// <summary>
/// Runs the status command of one profile: no window, no shell, no input, bounded output and time. The output
/// goes to the adapter and nowhere else.
/// </summary>
public static class AgentStatusCheck
{
    private const int MaximumCharacters = 64 * 1024;
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan EndGrace = TimeSpan.FromSeconds(5);

    /// <param name="executable">The full path of a native executable that the user approved.</param>
    /// <exception cref="OperationCanceledException">The started processes have then been ended.</exception>
    public static async Task<AgentStatusResult> RunAsync(IAgentAdapter adapter, AgentAccount account, string executable,
        CancellationToken cancellation, TimeSpan? timeLimit = null)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(executable);
        cancellation.ThrowIfCancellationRequested();
        Process? process;
        try { process = Start(adapter, account, executable); }
        catch (Exception) { process = null; }
        if (process is null) return new(AgentSignInState.Unknown, AgentStatusFailure.NotStarted);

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
                stop.CancelAfter(timeLimit ?? TimeLimit);
                process.StandardInput.Close();
                var output = ReadAsync(process.StandardOutput, Overflow);
                var error = ReadAsync(process.StandardError, Overflow);
                finished = Task.WhenAll(output, error, process.WaitForExitAsync(CancellationToken.None));
                await finished.WaitAsync(stop.Token).ConfigureAwait(false);
                cancellation.ThrowIfCancellationRequested();
                if (overflow) return new(AgentSignInState.Unknown, AgentStatusFailure.TooMuchOutput);
                var state = adapter.ReadStatus(new(process.ExitCode, await output.ConfigureAwait(false),
                    await error.ConfigureAwait(false)));
                return new(state, state == AgentSignInState.Unknown ? AgentStatusFailure.UnexpectedOutput : AgentStatusFailure.None);
            }
            catch (Exception)
            {
                cancellation.ThrowIfCancellationRequested();
                return new(AgentSignInState.Unknown, overflow ? AgentStatusFailure.TooMuchOutput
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

    private static Process? Start(IAgentAdapter adapter, AgentAccount account, string executable)
    {
        // A wrapper would run through the command shell, and a relative name would be searched for.
        if (account is not ConfigDirectoryAccount profile || !AgentProfileDirectory.IsAvailable(profile.Directory) ||
            !Path.IsPathFullyQualified(executable) ||
            !Path.GetExtension(executable).Equals(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true,
            // Project settings in an inherited working directory must not take part.
            WorkingDirectory = profile.Directory,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in adapter.StatusArguments) start.ArgumentList.Add(argument);
        var environment = adapter.EnvironmentFor(account)
            .ApplyTo(start.Environment.Select(pair => KeyValuePair.Create(pair.Key, pair.Value ?? "")));
        start.Environment.Clear();
        foreach (var (name, value) in environment) start.Environment[name] = value;
        return Process.Start(start);
    }

    private static async Task<string> ReadAsync(StreamReader stream, Action overflow)
    {
        var text = new StringBuilder();
        var buffer = new char[4096];
        var full = false;
        int read;
        while ((read = await stream.ReadAsync(buffer).ConfigureAwait(false)) > 0)
        {
            if (full) continue;
            if (text.Length + read > MaximumCharacters)
            {
                full = true;
                overflow();
            }
            else text.Append(buffer, 0, read);
        }
        return text.ToString();
    }
}
