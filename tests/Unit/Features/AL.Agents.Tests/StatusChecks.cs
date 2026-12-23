using System.Diagnostics;
using static AL.Agents.Tests.Checks;

namespace AL.Agents.Tests;

internal static class StatusChecks
{
    private static readonly TimeSpan Short = TimeSpan.FromSeconds(3);

    internal static async Task RunAsync()
    {
        // The variables of the user must not reach the probe.
        foreach (var name in (string[])["CLAUDE_CONFIG_DIR", "CODEX_HOME"]) Environment.SetEnvironmentVariable(name, null);
        Environment.SetEnvironmentVariable(StatusProbe.Switch, "1");
        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", "inherited");
        Environment.SetEnvironmentVariable("CODEX_API_KEY", "inherited");
        var root = Directory.CreateTempSubdirectory(StatusProbe.Prefix);
        try
        {
            await CheckAnswersAsync(root.FullName);
            await CheckLimitsAsync(root.FullName);
            await CheckNotStartedAsync(root.FullName);
            await CheckParentEndedAsync(root.FullName);
            // The probe folders are the working directories of processes that have just ended.
            root.Delete(recursive: true);
        }
        catch
        {
            Console.WriteLine("Agent status test folder kept: " + root.FullName);
            throw;
        }
        finally { Environment.SetEnvironmentVariable(StatusProbe.Switch, null); }
    }

    private static async Task CheckAnswersAsync(string root)
    {
        var claude = AgentCatalog.BuiltIn.Find("claude")!;
        var codex = AgentCatalog.BuiltIn.Find("codex")!;

        // Two profiles at the same time: each answers from its own directory.
        var work = Profile(root, "work", "signed-in");
        var home = Profile(root, "home", "signed-out");
        var results = await Task.WhenAll(Run(claude, work), Run(claude, home));
        Check(results[0] == new AgentStatusResult(AgentSignInState.SignedIn), $"signed in: {results[0]}");
        Check(results[1] == new AgentStatusResult(AgentSignInState.SignedOut), $"signed out: {results[1]}");
        foreach (var directory in (string[])[work, home])
        {
            var seen = File.ReadAllLines(Path.Combine(directory, StatusProbe.Report));
            Check(seen.Contains("ARGUMENTS=auth|status|--json") && seen.Contains("INPUT=0") &&
                seen.Contains("ANTHROPIC_API_KEY=") &&
                seen.Contains("DIRECTORY=" + directory, StringComparer.OrdinalIgnoreCase),
                "arguments, closed input, cleaned environment and working directory");
        }

        var other = Profile(root, "codex", "codex-signed-out");
        Check((await Run(codex, other)).State == AgentSignInState.SignedOut, "Codex reads the error output");
        Check(File.ReadAllLines(Path.Combine(other, StatusProbe.Report)) is var lines &&
            lines.Contains("ARGUMENTS=login|status") && lines.Contains("CODEX_API_KEY="), "Codex command and environment");

        var odd = await Run(claude, Profile(root, "odd", "unexpected"));
        Check(odd == new AgentStatusResult(AgentSignInState.Unknown, AgentStatusFailure.UnexpectedOutput) &&
            !odd.ToString().Contains(StatusProbe.Secret, StringComparison.Ordinal), $"unexpected output: {odd}");
    }

    private static async Task CheckLimitsAsync(string root)
    {
        var claude = AgentCatalog.BuiltIn.Find("claude")!;
        var timer = Stopwatch.StartNew();
        var large = await Run(claude, Profile(root, "large", "large"), TimeSpan.FromSeconds(30));
        Check(large == new AgentStatusResult(AgentSignInState.Unknown, AgentStatusFailure.TooMuchOutput) &&
            timer.Elapsed < TimeSpan.FromSeconds(20), $"large output on both streams: {large} after {timer.Elapsed}");

        var left = Profile(root, "helper", "helper");
        var answered = await Run(claude, left, TimeSpan.FromSeconds(30));
        Check(answered == new AgentStatusResult(AgentSignInState.SignedIn), $"answer with a helper left behind: {answered}");
        ExpectEnded(left, "helper after an answer");

        foreach (var mode in (string[])["hang", "child"])
        {
            var directory = Profile(root, mode, mode);
            timer.Restart();
            var result = await Run(claude, directory, Short);
            Check(result == new AgentStatusResult(AgentSignInState.Unknown, AgentStatusFailure.TimedOut) &&
                timer.Elapsed < TimeSpan.FromSeconds(15), $"{mode}: {result} after {timer.Elapsed}");
            ExpectEnded(directory, mode);
        }

        foreach (var mode in (string[])["hang", "child"])
        {
            var directory = Profile(root, "cancel-" + mode, mode);
            using var cancellation = new CancellationTokenSource();
            var running = AgentStatusCheck.RunAsync(claude, new ConfigDirectoryAccount(directory), Environment.ProcessPath!,
                cancellation.Token, TimeSpan.FromSeconds(30));
            var started = Path.Combine(directory, mode == "child" ? StatusProbe.ChildId : StatusProbe.Report);
            timer.Restart();
            while (!File.Exists(started) && timer.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(20);
            await Task.Delay(200);
            cancellation.Cancel();
            try
            {
                await running.WaitAsync(TimeSpan.FromSeconds(10));
                Check(false, $"cancelled {mode} returned a result");
            }
            catch (OperationCanceledException) { }
            ExpectEnded(directory, "cancelled " + mode);
        }
    }

    private static async Task CheckNotStartedAsync(string root)
    {
        var claude = AgentCatalog.BuiltIn.Find("claude")!;
        var directory = Profile(root, "none", "signed-in");
        var refused = new AgentStatusResult(AgentSignInState.Unknown, AgentStatusFailure.NotStarted);
        var wrapper = Path.Combine(root, "wrapper.cmd");
        File.WriteAllText(wrapper, "@echo off");
        var damaged = Path.Combine(root, "damaged.exe");
        File.WriteAllText(damaged, "not a program");
        foreach (var executable in (string[])[Path.Combine(root, "missing.exe"), "claude.exe", wrapper, damaged])
            Check(await AgentStatusCheck.RunAsync(claude, new ConfigDirectoryAccount(directory), executable,
                CancellationToken.None) == refused, "not started: " + Path.GetFileName(executable));
        Check(await Run(claude, Path.Combine(root, "gone")) == refused, "missing profile directory");
        Check(!File.Exists(Path.Combine(directory, StatusProbe.Report)), "a refused start ran the probe");
    }

    // Only the process that runs the check is ended, as by a crash; nothing in it gets to clean up.
    private static async Task CheckParentEndedAsync(string root)
    {
        var directory = Profile(root, "parent", "tree");
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        start.ArgumentList.Add(StatusProbe.Parent);
        start.ArgumentList.Add(directory);
        using var parent = Process.Start(start)!;
        try
        {
            var child = Path.Combine(directory, StatusProbe.ChildId);
            var timer = Stopwatch.StartNew();
            while (!File.Exists(child) && timer.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(20);
            await Task.Delay(200);
            Check(File.Exists(child) && !parent.HasExited, "the parent did not start the probe and its child");
            parent.Kill();
            parent.WaitForExit();
            ExpectEnded(directory, "parent ended");
        }
        finally
        {
            if (!parent.HasExited) parent.Kill(entireProcessTree: true);
        }
    }

    private static Task<AgentStatusResult> Run(IAgentAdapter adapter, string directory, TimeSpan? limit = null) =>
        AgentStatusCheck.RunAsync(adapter, new ConfigDirectoryAccount(directory), Environment.ProcessPath!,
            CancellationToken.None, limit);

    private static string Profile(string root, string name, string mode)
    {
        var directory = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        File.WriteAllText(Path.Combine(directory, StatusProbe.Mode), mode);
        return directory;
    }

    // The job ends its processes asynchronously, so a descendant gets a moment.
    private static void ExpectEnded(string directory, string what)
    {
        var ids = File.ReadAllLines(Path.Combine(directory, StatusProbe.Report))
            .Where(line => line.StartsWith("PID=", StringComparison.Ordinal)).Select(line => line[4..]).ToList();
        var child = Path.Combine(directory, StatusProbe.ChildId);
        if (File.Exists(child)) ids.Add(File.ReadAllText(child));
        foreach (var id in ids)
        {
            try
            {
                using var process = Process.GetProcessById(int.Parse(id));
                Check(process.WaitForExit(TimeSpan.FromSeconds(3)), $"{what}: process {id} still runs");
            }
            catch (ArgumentException) { }
        }
    }
}
