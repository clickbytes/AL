using System.IO.Pipes;
using AL.Agents;
using AL.Desktop;
using AL.Discovery;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Session.Transport;
using AL.Workspaces;

/// <summary>A saved shell with an account, against a scripted host on private pipes.</summary>
internal static class SavedAccountShellChecks
{
    internal static async Task RunAsync()
    {
        if (!OperatingSystem.IsWindows()) return;
        var folder = Directory.CreateTempSubdirectory("al-account-shell-");
        var passed = false;
        // A start reads Desktop preferences. Keep that away from the user's own.
        var previous = Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE");
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", Guid.NewGuid().ToString("D"));
        try
        {
            var work = new AgentProfile(Guid.NewGuid(), "Work", "claude", new ConfigDirectoryAccount(folder.FullName));

            var started = await StartAsync(work.Id, [work], agentHost: true, folder.FullName);
            Check(started.Link is not null && started.Create is { Op: "create.agent.shell", Text: "cmd" } create &&
                create.Agent?.ProfileId == work.Id && create.WorkingDirectory == folder.FullName &&
                AgentSessionProfiles.Shared.LastKnown(started.Link.SessionId) == work.Id,
                "a saved shell opens on its account");

            var missing = await StartAsync(Guid.NewGuid(), [work], agentHost: true, "");
            Check(missing is { Link: null, Create: null } && missing.Message.Contains("no longer exists"),
                "a missing account starts nothing");

            var older = await StartAsync(work.Id, [work], agentHost: false, "");
            Check(older is { Link: null, Create: null } &&
                older.Message == "This session host cannot start agents with a profile.",
                "an older host starts nothing");

            var agent = await StartAgentAsync(work.Id, agentHost: true, sameHost: true, folder.FullName);
            Check(agent.Link is not null && agent.Create is { Op: "create.agent" } resumed && resumed.Agent?.ProfileId == work.Id &&
                resumed.Cli?.WorkingDirectory == folder.FullName &&
                AgentSessionProfiles.Shared.LastKnown(agent.Link.SessionId) == work.Id, "a saved pane starts its agent");
            var replaced = await StartAgentAsync(work.Id, agentHost: true, sameHost: false, folder.FullName);
            Check(replaced is { Link: null, Create: null } && replaced.Message.Contains("Nothing was started"),
                "another host starts no agent");
            var refused = await StartAgentAsync(work.Id, agentHost: false, sameHost: true, folder.FullName);
            Check(refused is { Link: null, Create: null } && refused.Message.Length > 0, "an older host starts no agent");
            passed = true;
            Console.WriteLine("PASS saved shells and agents keep their account; a missing account and another or older host start nothing");
        }
        finally
        {
            Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", previous);
            if (passed) folder.Delete(true);
            else Console.WriteLine($"Test data kept in {folder.FullName}");
        }
    }

    private sealed record Outcome(WorkspaceSessionLink? Link, Request? Create, string Message);

    private static Task<Outcome> StartAsync(Guid account, AgentProfile[] accounts, bool agentHost, string folder) =>
        WithHostAsync(agentHost, (open, generation, report) => SavedProfileLauncher.StartAsync(
            new(Guid.NewGuid(), "cmd", Session: new(Guid.NewGuid(), Guid.NewGuid()), AgentProfileId: account), folder, null,
            generation, () => true, new ScreenProfileRecovery(), report, open, () => accounts));

    private static Task<Outcome> StartAgentAsync(Guid account, bool agentHost, bool sameHost, string folder) =>
        WithHostAsync(agentHost, async (open, generation, report) =>
        {
            var file = Environment.ProcessPath!;
            var approval = new CliApproval(
                new("claude", "Claude Code", file, CliSource.Manual, null, null, CliFileKind.NativeExecutable),
                new(1, DateTime.UnixEpoch, new string('A', 64)));
            var started = await PaneAgentLauncher.StartAsync(account, sameHost ? generation : Guid.NewGuid(), () => true,
                owner => owner.CreateAgentAsync(account, approval, AgentStartMode.PickConversation, null, folder, (80, 24)),
                report, open);
            return started is null ? null : new WorkspaceSessionLink(generation, started.Id);
        });

    private static async Task<Outcome> WithHostAsync(bool agentHost,
        Func<Func<SessionController>, Guid, Action<string>, Task<WorkspaceSessionLink?>> start)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var generation = Guid.NewGuid();
        var client = Guid.NewGuid();
        var names = (Control: $"al-account-{Guid.NewGuid():N}", Data: $"al-account-{Guid.NewGuid():N}");
        using var control = Server(names.Control);
        using var data = Server(names.Data);
        Request? created = null;
        var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<Connection> OpenAsync(CancellationToken ct)
        {
            var controlPipe = await ConnectAsync(control, names.Control, ct);
            var dataPipe = await ConnectAsync(data, names.Data, ct);
            connected.TrySetResult();
            return new Connection(new SessionClient(new(controlPipe, default), new(dataPipe, default),
                new Reply(Guid.NewGuid(), generation, client)));
        }

        var session = new SessionInfo(Guid.NewGuid(), "cmd", 1, 1, 1, false, false);
        var host = Task.Run(async () =>
        {
            await connected.Task.WaitAsync(limit.Token);
            try
            {
                while (true)
                {
                    var request = await Wire.ReadRequestAsync(control, limit.Token);
                    var reply = new Reply(request.RequestId, generation, client);
                    if (request.Op.StartsWith("create", StringComparison.Ordinal)) created = request;
                    await Wire.SendAsync(control, request.Op switch
                    {
                        "shells" => reply with { Shells = ["cmd"] },
                        "list" => reply with { Sessions = created is null ? [] : [session] },
                        "agent.capabilities" => agentHost ? reply with { AgentVersion = 1 }
                            : reply with { Error = SessionErrorCodes.UnknownOp },
                        "create.agent" or "create.agent.shell" => reply with { Info = session },
                        "detach" => reply,
                        _ => reply with { Error = SessionErrorCodes.UnknownOp }
                    }, limit.Token);
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
        }, limit.Token);

        var message = "";
        var link = await start(() => new SessionController(new SessionConnection(OpenAsync)), generation,
            text => message = text).WaitAsync(limit.Token);
        limit.Cancel();
        try { await host; }
        catch (OperationCanceledException) { }
        return new Outcome(link, created, message);
    }

    private static NamedPipeServerStream Server(string name) => new(name, PipeDirection.InOut, 1,
        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    private static async Task<NamedPipeClientStream> ConnectAsync(NamedPipeServerStream server, string name, CancellationToken ct)
    {
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await Task.WhenAll(server.WaitForConnectionAsync(ct), pipe.ConnectAsync(ct));
        return pipe;
    }

    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }
}
