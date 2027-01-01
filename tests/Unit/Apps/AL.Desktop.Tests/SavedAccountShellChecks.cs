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
    private static readonly AgentSessionProfiles Profiles = new();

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

            var started = await StartAsync(work.Id, [work], folder.FullName);
            Check(started.Link is not null && started.Create is { Op: "create.agent.shell", Text: "cmd" } create &&
                create.Agent?.ProfileId == work.Id && create.WorkingDirectory == folder.FullName &&
                Profiles.LastKnown(started.Link.SessionId) == work.Id,
                "a saved shell opens on its account");

            var missing = await StartAsync(Guid.NewGuid(), [work], "");
            Check(missing is { Link: null, Create: null } && missing.Message.Contains("no longer exists"),
                "a missing account starts nothing");

            var agent = await StartAgentAsync(work.Id, sameHost: true, folder.FullName);
            Check(agent.Link is not null && agent.Create is { Op: "create.agent" } resumed && resumed.Agent?.ProfileId == work.Id &&
                resumed.Cli?.WorkingDirectory == folder.FullName &&
                Profiles.LastKnown(agent.Link.SessionId) == work.Id, "a saved pane starts its agent");
            var replaced = await StartAgentAsync(work.Id, sameHost: false, folder.FullName);
            Check(replaced is { Link: null, Create: null } && replaced.Message.Contains("Nothing was started"),
                "another host starts no agent");

            // The connection of a start lives only as long as the start, and the window still hears it.
            const string limited = "The host has reached its terminal limit.";
            foreach (var full in new[]
                     {
                         await StartAsync(work.Id, [work], "", SessionErrorCodes.SessionLimit),
                         await SplitAsync(SessionErrorCodes.SessionLimit),
                         await StartAgentAsync(work.Id, sameHost: true, folder.FullName, SessionErrorCodes.SessionLimit)
                     })
                Check(full.Link is null && full.Reports.SequenceEqual([(limited, NoticeSeverity.Failure)]),
                    "a refusal of the host is a failure that reaches the window");
            passed = true;
            Console.WriteLine("PASS saved shells and agents keep their account; a missing account and another host start nothing");
        }
        finally
        {
            Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", previous);
            if (passed) folder.Delete(true);
            else Console.WriteLine($"Test data kept in {folder.FullName}");
        }
    }

    private sealed record Outcome(WorkspaceSessionLink? Link, Request? Create, string Message,
        IReadOnlyList<(string Text, NoticeSeverity Severity)> Reports);

    private static Task<Outcome> StartAsync(Guid account, AgentProfile[] accounts, string folder,
        string? refuse = null)
    {
        var recovery = new ScreenProfileRecovery();
        var source = new WorkspaceSessionLink(Guid.NewGuid(), Guid.NewGuid());
        return WithHostAsync(async (open, generation, report, said) =>
        {
            var link = await SavedProfileLauncher.StartAsync(new(Guid.NewGuid(), "cmd", Session: source,
                AgentProfileId: account), folder, null, generation, Profiles, () => true, recovery, report, said,
                open, () => accounts);
            if (recovery.Attempted(generation, source) != (link is not null))
                throw new InvalidOperationException("Only a start that gave a terminal counts as an attempt.");
            return link;
        }, refuse);
    }

    // A split starts its terminal on a connection of its own, before any pane exists.
    private static Task<Outcome> SplitAsync(string refuse) => WithHostAsync(async (open, generation, report, said) =>
    {
        var pane = new WorkspacePane(Guid.NewGuid(), Guid.NewGuid());
        if (!WorkspaceLayout.TryRestore(pane, pane.PaneId, out var layout)) throw new InvalidOperationException("Layout.");
        await using var split = new PaneSplitOperation(layout, WorkspaceAxis.Horizontal, generation,
            PaneSplitStart.Shell("cmd", null, ShellStarter.BuiltInOnly), open);
        var next = await split.PrepareAsync(() => true,
            _ => throw new InvalidOperationException("Nothing was started."), report, said);
        return next is null ? null : new WorkspaceSessionLink(generation, Guid.NewGuid());
    }, refuse);

    private static Task<Outcome> StartAgentAsync(Guid account, bool sameHost, string folder, string? refuse = null) =>
        WithHostAsync(async (open, generation, report, said) =>
        {
            var file = Environment.ProcessPath!;
            var approval = new CliApproval(
                new("claude", "Claude Code", file, CliSource.Manual, null, null, CliFileKind.NativeExecutable),
                new(1, DateTime.UnixEpoch, new string('A', 64)));
            var started = await PaneAgentLauncher.StartAsync(account, sameHost ? generation : Guid.NewGuid(), Profiles,
                () => true,
                owner => owner.CreateAgentAsync(account, approval, AgentStartMode.PickConversation, null, folder, (80, 24)),
                report, said, open);
            return started is null ? null : new WorkspaceSessionLink(generation, started.Id);
        }, refuse);

    private static async Task<Outcome> WithHostAsync(
        Func<Func<SessionController>, Guid, Action<string>, SessionReport,
            Task<WorkspaceSessionLink?>> start, string? refuse)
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
                        _ when refuse is not null && request.Op.StartsWith("create", StringComparison.Ordinal) =>
                            reply with { Error = refuse },
                        "create.agent" or "create.agent.shell" => reply with { Info = session },
                        "detach" => reply,
                        _ => reply with { Error = SessionErrorCodes.UnknownOp }
                    }, limit.Token);
                }
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
        }, limit.Token);

        var message = "";
        var reports = new List<(string, NoticeSeverity)>();
        var link = await start(() => new SessionController(new SessionConnection(OpenAsync)), generation,
            text => message = text, (text, severity, _) => reports.Add((text, severity))).WaitAsync(limit.Token);
        limit.Cancel();
        try { await host; }
        catch (OperationCanceledException) { }
        return new Outcome(link, created, message, reports);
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
