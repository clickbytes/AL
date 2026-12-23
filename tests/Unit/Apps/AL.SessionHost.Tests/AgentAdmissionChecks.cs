using AL.Session.Contracts;
using AL.Session.Transport;

namespace AL.SessionHost.Tests;

/// <summary>Refusals, what the provider is asked to start, and how agents are admitted.</summary>
internal static class AgentAdmissionChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await CheckRefusalsAsync(limit.Token);
        await CheckInstanceProfilesAsync(limit.Token);
        await CheckAdmissionAsync(limit.Token);
    }

    // Without an injected store the host reads the file of its own test instance.
    private static async Task CheckInstanceProfilesAsync(CancellationToken ct)
    {
        const string variable = "AL_SESSION_INSTANCE";
        var previous = Environment.GetEnvironmentVariable(variable);
        var instance = Guid.NewGuid();
        var folder = Path.Combine(Path.GetTempPath(), "AL-agent-tests", instance.ToString("N"));
        var passed = false;
        try
        {
            Environment.SetEnvironmentVariable(variable, instance.ToString("N"));
            var profile = new AL.Agents.AgentProfileStore(Path.Combine(folder, "profiles.json"))
                .CreateNew("isolated", "claude", Path.Combine(folder, "account"));
            var provider = new FakeProvider();
            var directory = new SessionDirectory(provider);
            var request = new Request("create.agent.shell", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                Text: "fake", Columns: 80, Rows: 24, Agent: new(profile.Id));
            var reply = await directory.HandleAsync(request, new(request.RequestId, request.Generation, request.Client),
                false, ct);
            Check(reply.Error is null && provider.Context!.Environment["CLAUDE_CONFIG_DIR"] ==
                Path.Combine(folder, "account"), "the host reads the profiles of its instance");
            await directory.ReapAsync(all: true);
            passed = true;
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, previous);
            if (!passed) Console.WriteLine($"Instance profile fixture kept at {folder}");
            else Directory.Delete(folder, recursive: true);
        }
    }

    private static async Task CheckRefusalsAsync(CancellationToken ct)
    {
        var provider = new FakeProvider();
        using var fixture = new AgentFixture(provider);
        var executable = Path.Combine(fixture.Root, "agent.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), executable);
        var cli = AgentFixture.Approve("claude", executable, fixture.Root);
        var profile = fixture.Profile("work", "claude");
        var moved = fixture.Profile("moved", "claude");
        Directory.Delete(AgentFixture.Folder(moved));

        async Task Refused(Request request, string error)
        {
            var reply = await fixture.Send(request, ct);
            Check(reply.Error == error && reply.Info is null, $"expected {error}, got {reply.Error}");
            var domains = await fixture.Send(fixture.New("domains"), ct);
            Check(provider.Opened.Count == 0 && domains.RootReservedSlots == 0, $"{error} starts and reserves nothing");
        }

        await Refused(fixture.Agent(Guid.NewGuid(), cli), SessionErrorCodes.UnknownAgentProfile);
        await Refused(fixture.Shell(Guid.NewGuid(), "fake"), SessionErrorCodes.UnknownAgentProfile);
        await Refused(fixture.Agent(moved.Id, cli), SessionErrorCodes.AgentDirectoryUnavailable);
        await Refused(fixture.Shell(moved.Id, "fake"), SessionErrorCodes.AgentDirectoryUnavailable);
        await Refused(fixture.Agent(profile.Id, cli with { ProviderId = "codex" }), SessionErrorCodes.AgentExecutableMismatch);
        await Refused(fixture.Agent(profile.Id, cli with { Sha256 = new string('A', 64) }), SessionErrorCodes.CliApprovalChanged);
        await Refused(fixture.Agent(profile.Id, cli with { Arguments = ["--help"] }), SessionErrorCodes.InvalidAgentLaunch);
        await Refused(fixture.Agent(profile.Id, cli, AgentStartMode.Resume), SessionErrorCodes.InvalidAgentLaunch);
        await Refused(fixture.Agent(profile.Id, cli, AgentStartMode.Resume, "--help"), SessionErrorCodes.InvalidAgentLaunch);
        await Refused(fixture.Agent(profile.Id, cli, AgentStartMode.Fork), SessionErrorCodes.InvalidAgentLaunch);
        await Refused(fixture.Agent(profile.Id, cli, AgentStartMode.SignIn, Guid.NewGuid().ToString()), SessionErrorCodes.InvalidAgentLaunch);
        await Refused(fixture.Agent(profile.Id, cli, AgentStartMode.New, Guid.NewGuid().ToString()), SessionErrorCodes.InvalidAgentLaunch);
        await Refused(fixture.Agent(profile.Id, cli, (AgentStartMode)9), SessionErrorCodes.InvalidAgentLaunch);
        await Refused(fixture.Shell(profile.Id, "unknown"), SessionErrorCodes.UnsupportedShell);
        await Refused(fixture.Shell(profile.Id, "fake") with { WorkingDirectory = Path.Combine(fixture.Root, "missing") },
            SessionErrorCodes.InvalidWorkingDirectory);
        await Refused(fixture.New("create") with { Text = "fake", Columns = 80, Rows = 24, Agent = new(profile.Id) },
            SessionErrorCodes.InvalidAgentLaunch);
        File.AppendAllText(executable, "changed");
        await Refused(fixture.Agent(profile.Id, cli), SessionErrorCodes.CliApprovalChanged);

        var saved = File.ReadAllText(fixture.StorePath);
        foreach (var broken in (string[])["{", """{"version":9,"profiles":[]}"""])
        {
            File.WriteAllText(fixture.StorePath, broken);
            await Refused(fixture.Agent(profile.Id, cli), SessionErrorCodes.AgentProfilesUnreadable);
        }
        File.WriteAllText(fixture.StorePath, saved.Replace("\"claude\"", "\"other\"", StringComparison.Ordinal));
        await Refused(fixture.Agent(profile.Id, cli), SessionErrorCodes.UnsupportedAgent);
        await Refused(fixture.Shell(profile.Id, "fake"), SessionErrorCodes.UnsupportedAgent);
        fixture.Passed();
    }

    private static async Task CheckAdmissionAsync(CancellationToken ct)
    {
        var provider = new FakeProvider();
        using var fixture = new AgentFixture(provider);
        var profile = fixture.Profile("work", "claude");
        var cli = AgentFixture.Approve("claude", Environment.ProcessPath!, fixture.Root);

        var first = (await fixture.Send(fixture.Agent(profile.Id, cli), ct)).Info!;
        Check(provider.Context!.Limits == TerminalJobLimits.Agent && provider.Arguments is ["--session-id", _] &&
            provider.Context.Environment["CLAUDE_CONFIG_DIR"] == AgentFixture.Folder(profile),
            "the provider receives the resolved context");
        async Task<int> Reserved() => (await fixture.Send(fixture.New("domains"), ct)).RootReservedSlots!.Value;
        Check(await Reserved() == 1, "an agent takes one slot, like any terminal");

        const string conversation = "0f8fad5b-d9cb-469f-a165-70867728950e";
        foreach (var (start, id, arguments) in ((AgentStartMode, string?, string[])[])
            [(AgentStartMode.SignIn, null, ["auth", "login"]), (AgentStartMode.Fork, conversation, ["--resume", conversation, "--fork-session"])])
        {
            var opened = (await fixture.Send(fixture.Agent(profile.Id, cli, start, id), ct)).Info!;
            Check(provider.Arguments!.SequenceEqual(arguments), $"arguments of {start}");
            await fixture.Send(fixture.New("close", opened.Id, opened.Epoch), ct);
        }

        // Four agents in the background next to four local terminals fill the host, whatever their caps.
        var background = fixture.Agent(profile.Id, cli) with { Domain = "background" };
        var ordinary = fixture.New("create") with { Text = "fake", Columns = 80, Rows = 24 };
        var others = new List<SessionInfo>();
        for (var i = 0; i < 4; i++) others.Add((await fixture.Send(background, ct)).Info!);
        Check((await fixture.Send(background, ct)).Error == SessionErrorCodes.SessionLimit, "background holds four agents");
        for (var i = 0; i < 3; i++) others.Add((await fixture.Send(ordinary, ct)).Info!);
        Check(await Reserved() == 8 &&
            (await fixture.Send(fixture.Agent(profile.Id, cli), ct)).Error == SessionErrorCodes.SessionLimit &&
            (await fixture.Send(ordinary, ct)).Error == SessionErrorCodes.SessionLimit,
            "admission holds for agents and shells");

        foreach (var value in (string[])["1000", "4000"])
        {
            var set = await fixture.Send(fixture.New("resources.cpu", first.Id, first.Epoch) with { Text = value }, ct);
            Check(set.Error is null && await Reserved() == 8, $"a cap up to the starting one keeps its share: {set.Error}");
        }

        foreach (var session in others.Prepend(first))
            await fixture.Send(fixture.New("close", session.Id, session.Epoch), ct);
        Check(await Reserved() == 0 && (await fixture.Send(fixture.New("agent.sessions"), ct)).Profiles!.Length == 0,
            "closing releases slots and mappings");

        // Eight agents also fit: their memory and process caps are not shared out between them.
        for (var i = 0; i < 8; i++)
            Check((await fixture.Send(fixture.Agent(profile.Id, cli), ct)).Error is null, "eight agents");
        await fixture.Sessions.ReapAsync(all: true);

        var third = (await fixture.Send(fixture.Shell(profile.Id, "fake"), ct)).Info!;
        provider.Opened.Last().ProcessExited = true;
        await fixture.Sessions.ReapAsync();
        Check(third.Shell == "fake" && await Reserved() == 0 &&
            (await fixture.Send(fixture.New("agent.sessions"), ct)).Profiles!.Length == 0, "an exited shell leaves nothing");
        Check((await fixture.Send(fixture.New("agent.capabilities"), ct)).AgentVersion == 1, "capability");
        fixture.Passed();
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
