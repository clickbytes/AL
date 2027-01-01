using System.Diagnostics;

namespace AL.Agents.Tests;

/// <summary>
/// This test program also stands in for the status command of an agent CLI. The fixture profile says how to
/// behave, and the probe writes what it was started with into that folder.
/// </summary>
internal static class StatusProbe
{
    internal const string Switch = "AL_STATUS_PROBE";
    internal const string Prefix = "al-status-";
    internal const string Mode = "mode.txt";
    internal const string Report = "seen.txt";
    internal const string ChildId = "child.txt";
    internal const string Child = "--probe-child";
    internal const string Parent = "--probe-parent";
    internal const string Secret = "someone@example.invalid";

    /// <summary>Longer than any check waits, so a process that is not ended fails its check instead of leaving.</summary>
    internal static TimeSpan Endless => CheckLimits.Hang * 5;

    internal static bool Requested => Environment.GetEnvironmentVariable(Switch) == "1";

    internal static int Run(string[] args)
    {
        if (args is [Child])
        {
            Thread.Sleep(Endless);
            return 0;
        }
        // Stands in for AL: runs a status check until the test ends this process.
        if (args is [Parent, var profile])
        {
            AgentStatusCheck.RunAsync(AgentCatalog.BuiltIn.Find("claude")!, new ConfigDirectoryAccount(profile),
                Environment.ProcessPath!, CancellationToken.None, Endless).GetAwaiter().GetResult();
            return 0;
        }
        // Only ever write into a fixture, never into a configuration directory that the test inherited.
        var directory = new[] { "CLAUDE_CONFIG_DIR", "CODEX_HOME" }.Select(Environment.GetEnvironmentVariable)
            .FirstOrDefault(path => Path.GetFileName(Path.GetDirectoryName(path))?
                .StartsWith(Prefix, StringComparison.Ordinal) == true);
        if (directory is null) return 9;
        if (args is ["agents", "--json"] or ["app-server"]) return ConversationChecks.Answer(directory, args);
        // Returns at once only when standard input is closed.
        var input = Console.In.ReadToEnd();
        File.WriteAllLines(Path.Combine(directory, Report),
        [
            "ARGUMENTS=" + string.Join('|', args), "INPUT=" + input.Length,
            "DIRECTORY=" + Environment.CurrentDirectory, "PID=" + Environment.ProcessId,
            "ANTHROPIC_API_KEY=" + Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY"),
            "CODEX_API_KEY=" + Environment.GetEnvironmentVariable("CODEX_API_KEY")
        ]);
        switch (File.ReadAllText(Path.Combine(directory, Mode)))
        {
            case "signed-in":
                Console.WriteLine($$"""{"loggedIn":true,"email":"{{Secret}}"}""");
                return 0;
            case "signed-out":
                Console.WriteLine("""{"loggedIn":false}""");
                return 1;
            case "codex-signed-out":
                Console.Error.WriteLine("Not logged in");
                return 1;
            case "unexpected":
                Console.WriteLine("Hello " + Secret);
                return 3;
            case "large":
                var line = new string('x', 1000) + Secret;
                for (var index = 0; index < 2000; index++)
                {
                    Console.Out.WriteLine(line);
                    Console.Error.WriteLine(line);
                }
                return 0;
            case "hang":
                Thread.Sleep(Endless);
                return 0;
            case "child":
                // The child inherits both outputs and keeps them open after this process has answered.
                StartChild(directory);
                Console.WriteLine("""{"loggedIn":true}""");
                return 0;
            case "tree":
                StartChild(directory);
                Thread.Sleep(Endless);
                return 0;
            case "helper":
                // Started without the outputs, so the command finishes while the helper still runs.
                using (var helper = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, Child)
                    { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden })!)
                    File.WriteAllText(Path.Combine(directory, ChildId), helper.Id.ToString());
                Console.WriteLine("""{"loggedIn":true}""");
                return 0;
            default:
                return 8;
        }
    }

    private static void StartChild(string directory)
    {
        using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, Child) { UseShellExecute = false })!;
        File.WriteAllText(Path.Combine(directory, ChildId), child.Id.ToString());
    }
}
