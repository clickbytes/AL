using System.Text.Json;
using AL.Session.Contracts;
using AL.Session.Transport;

namespace AL.SessionHost.Tests;

/// <summary>Real processes: what reaches an agent, a profile shell and their jobs.</summary>
internal static class AgentLaunchChecks
{
    private static readonly string[] Canaries =
        ["ANTHROPIC_API_KEY", "CODEX_API_KEY", "CLAUDECODE", "CLAUDE_CODE_MESSAGING_TOKEN", "CLAUDE_CODE_MESSAGING_SOCKET"];

    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = limit.Token;
        // Cleared as well, so that a configuration directory of the person running the test never reaches a probe.
        string[] changed = [.. Canaries, AgentProbe.Switch, "AL_AGENT_INHERITED", "CLAUDE_CONFIG_DIR", "CODEX_HOME"];
        var previous = changed.Select(Environment.GetEnvironmentVariable).ToArray();
        try
        {
            foreach (var name in changed) Environment.SetEnvironmentVariable(name, null);
            foreach (var name in Canaries) Environment.SetEnvironmentVariable(name, "fixture-only");
            Environment.SetEnvironmentVariable(AgentProbe.Switch, "1");
            Environment.SetEnvironmentVariable("AL_AGENT_INHERITED", "from-host");
            await CheckAsync(ct);
        }
        finally
        {
            for (var i = 0; i < changed.Length; i++) Environment.SetEnvironmentVariable(changed[i], previous[i]);
        }
    }

    private static async Task CheckAsync(CancellationToken ct)
    {
        using var fixture = new AgentFixture(new AL.Terminal.WindowsTerminalProvider());
        var executable = Environment.ProcessPath!;
        var first = fixture.Profile("first", "claude");
        var second = fixture.Profile("second", "claude");
        var codex = fixture.Profile("codex", "codex");
        var cli = AgentFixture.Approve("claude", executable, fixture.Root);
        try
        {
            const string conversation = "0f8fad5b-d9cb-469f-a165-70867728950e";
            var one = await StartAsync(fixture.Agent(first.Id, cli));
            var two = await StartAsync(fixture.Agent(second.Id, cli, AgentStartMode.Resume, conversation));
            var reportOne = await ReportAsync(first, ct);
            var reportTwo = await ReportAsync(second, ct);
            Check(reportOne["CLAUDE_CONFIG_DIR"] == AgentFixture.Folder(first) &&
                reportTwo["CLAUDE_CONFIG_DIR"] == AgentFixture.Folder(second), "each profile has its directory");
            Check(Canaries.Except(["CODEX_API_KEY"]).All(name => reportOne[name] == "") &&
                reportOne["CODEX_API_KEY"] == "fixture-only", "the adapter's account variables are removed");
            Check(reportOne["PATH"] == Environment.GetEnvironmentVariable("PATH") &&
                reportOne["AL_AGENT_INHERITED"] == "from-host", "the rest of the host environment is inherited");
            Check(reportOne["ARGUMENTS"].StartsWith("--session-id|", StringComparison.Ordinal) &&
                Guid.TryParseExact(reportOne["ARGUMENTS"][13..], "D", out _) && reportTwo["ARGUMENTS"] == "--resume|" + conversation, "resume arguments");

            var resources = (await fixture.Send(fixture.New("resources", one.Id), ct)).Resources!;
            var expected = TerminalJobLimits.Agent;
            Check(resources.RequestedCpuBasisPoints.Value == expected.CpuBasisPoints &&
                resources.LocalCpuBasisPoints.Value == expected.CpuBasisPoints &&
                resources.RequestedMemoryBytes.Value == expected.MemoryBytes &&
                resources.LocalMemoryBytes.Value == expected.MemoryBytes &&
                resources.RequestedProcesses.Value == expected.Processes &&
                resources.LocalProcesses.Value == expected.Processes, "the job enforces and reports agent limits");

            var listed = await fixture.Send(fixture.New("agent.sessions"), ct);
            Check(listed.Profiles!.ToHashSet().SetEquals([new(one.Id, first.Id), new(two.Id, second.Id)]),
                "profiles of the live sessions");
            await CloseAsync(one);
            Check((await fixture.Send(fixture.New("agent.sessions"), ct)).Profiles!.Single() == new SessionProfile(two.Id, second.Id),
                "the mapping ends with its session");
            await CloseAsync(two);

            var picker = await StartAsync(fixture.Agent(codex.Id, AgentFixture.Approve("codex", executable, fixture.Root),
                AgentStartMode.PickConversation));
            var reportCodex = await ReportAsync(codex, ct);
            Check(reportCodex["CODEX_HOME"] == AgentFixture.Folder(codex) && reportCodex["CODEX_API_KEY"] == "" &&
                reportCodex["ARGUMENTS"] == "--no-daemon|-c|tui.terminal_title=['thread-id']|resume", "Codex profile and picker");
            await CloseAsync(picker);

            File.Delete(Path.Combine(AgentFixture.Folder(first), AgentProbe.Report));
            var shell = await StartAsync(fixture.Shell(first.Id, "cmd") with { WorkingDirectory = fixture.Root });
            Check(shell.Shell == "cmd", "a profile shell keeps its shell name");
            var typed = await fixture.Send(fixture.New("write", shell.Id, shell.Epoch) with { Text = $"\"{executable}\" typed\r" }, ct);
            Check(typed.Error is null, "typed command");
            var reportShell = await ReportAsync(first, ct);
            Check(reportShell["CLAUDE_CONFIG_DIR"] == AgentFixture.Folder(first) && reportShell["ANTHROPIC_API_KEY"] == "" &&
                reportShell["AL_AGENT_INHERITED"] == "from-host" && reportShell["ARGUMENTS"] == "typed" &&
                reportShell[AL.Agents.InheritedAccount.Marker] == "CLAUDE_CONFIG_DIR",
                "a CLI typed into a profile shell uses that account");
            var shellResources = (await fixture.Send(fixture.New("resources", shell.Id), ct)).Resources!;
            Check(shellResources.LocalProcesses.Value == expected.Processes &&
                shellResources.LocalMemoryBytes.Value == expected.MemoryBytes, "a profile shell has agent limits");

            var ordinary = await StartAsync(fixture.New("create") with { Text = "cmd", Columns = 80, Rows = 24 });
            var ordinaryResources = (await fixture.Send(fixture.New("resources", ordinary.Id), ct)).Resources!;
            Check(ordinaryResources.LocalProcesses.Value == TerminalResourceSnapshot.ProcessPolicyMax &&
                ordinaryResources.LocalMemoryBytes.Value == TerminalResourceSnapshot.MemoryPolicyMaxBytes &&
                ordinaryResources.LocalCpuBasisPoints.Value == TerminalResourceSnapshot.DefaultCpuBasisPoints,
                "ordinary shells keep their limits");
            Check((await fixture.Send(fixture.New("agent.sessions"), ct)).Profiles!.Single().SessionId == shell.Id,
                "an ordinary shell has no profile");

            // An older client rejects unknown members, so replies to its requests must not carry new ones.
            var list = await fixture.Send(fixture.New("list"), ct);
            var json = JsonSerializer.Serialize(list.Sessions!, TestJson.Default.SessionInfoArray);
            Check(list is { Profiles: null, AgentVersion: null } && !json.Contains("Profile", StringComparison.Ordinal),
                "old replies are unchanged");
            fixture.Passed();
        }
        finally { await fixture.Sessions.ReapAsync(all: true); }

        async Task<SessionInfo> StartAsync(Request request)
        {
            var reply = await fixture.Send(request, ct);
            Check(reply is { Error: null, Info: not null }, $"{request.Op}: {reply.Error}");
            return reply.Info!;
        }

        async Task CloseAsync(SessionInfo session) =>
            Check((await fixture.Send(fixture.New("close", session.Id, session.Epoch), ct)).Error is null, "close");
    }

    private static async Task<Dictionary<string, string>> ReportAsync(AL.Agents.AgentProfile profile, CancellationToken ct)
    {
        var report = Path.Combine(AgentFixture.Folder(profile), AgentProbe.Report);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        while (!File.Exists(report)) await Task.Delay(50, limit.Token);
        return AgentProbe.ReadReport(report).Select(line => line.Split('=', 2)).ToDictionary(part => part[0], part => part[1]);
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(SessionInfo[]))]
internal sealed partial class TestJson : System.Text.Json.Serialization.JsonSerializerContext;
