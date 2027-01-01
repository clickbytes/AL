using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Session.Transport;
using Modules;

internal static class ControlFrameChecks
{
    internal static async Task RunAsync()
    {
        await RunMatrixAsync(typed: false);
        await RunMatrixAsync(typed: true);
    }

    private static async Task RunMatrixAsync(bool typed)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct = limit.Token;
        var name = $"al-control-frames-{Guid.NewGuid():N}";
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var control = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        using var data = new NamedPipeClientStream(".", $"{name}-unused", PipeDirection.InOut);
        var connected = server.WaitForConnectionAsync(ct);
        await control.ConnectAsync(ct);
        await connected;
        var hello = new Reply(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await using var client = new SessionClient(new(control, default), new(data, default), hello);
        var ids = new HashSet<Guid>();
        var clientContracts = typeof(SessionClient).GetInterfaces()
            .Where(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IClient<,>))
            .Select(contract =>
            {
                var arguments = contract.GetGenericArguments();
                return (Request: arguments[0], Response: arguments[1]);
            }).ToHashSet();
        Check(clientContracts.SetEquals(new[]
        {
            (typeof(ListSessions), typeof(SessionInfo[])), (typeof(AttachSession), typeof(SessionInfo)),
            (typeof(TakeSession), typeof(SessionInfo)), (typeof(ClaimSession), typeof(SessionInfo)),
            (typeof(DetachSession), typeof(SessionAcknowledgement)), (typeof(CloseSession), typeof(SessionAcknowledgement)),
            (typeof(CreateShell), typeof(SessionInfo)), (typeof(CreateDomainShell), typeof(SessionInfo)),
            (typeof(CreateFolderShell), typeof(SessionInfo)), (typeof(CreateCliSession), typeof(SessionInfo)),
            (typeof(CreateProviderSession), typeof(SessionInfo)), (typeof(CreateSshSession), typeof(SessionInfo)),
            (typeof(ReadSessionResources), typeof(TerminalResourceSnapshot)),
            (typeof(SetSessionLimits), typeof(TerminalResourceSnapshot)),
            (typeof(ListAdmissionDomains), typeof(TerminalDomainsSnapshot)),
            (typeof(SetDomainSlotLimit), typeof(TerminalDomainsSnapshot)),
            (typeof(CreateAgentSession), typeof(SessionInfo)), (typeof(CreateAgentShell), typeof(SessionInfo)),
            (typeof(ListSessionProfiles), typeof(SessionProfile[])),
            (typeof(ListSessionPrograms), typeof(SessionProgram[])),
            (typeof(ReadSessionPrompts), typeof(TerminalPrompts)),
            (typeof(ReadSessionEnd), typeof(SessionEndAnswer)),
            (typeof(ReadSessionIdle), typeof(SessionIdle)), (typeof(EndIdleSession), typeof(SessionAcknowledgement))
        }), "client route contracts");
        IClient<CreateShell, SessionInfo> shellClient = client;
        IClient<CreateDomainShell, SessionInfo> domainClient = client;
        IClient<CreateFolderShell, SessionInfo> folderClient = client;
        IClient<CreateCliSession, SessionInfo> cliClient = client;
        IClient<CreateProviderSession, SessionInfo> providerClient = client;
        IClient<CreateSshSession, SessionInfo> sshClient = client;
        IClient<ReadSessionResources, TerminalResourceSnapshot> usageClient = client;
        IClient<SetSessionLimits, TerminalResourceSnapshot> limitsClient = client;
        IClient<ListAdmissionDomains, TerminalDomainsSnapshot> domainsClient = client;
        IClient<SetDomainSlotLimit, TerminalDomainsSnapshot> slotsClient = client;

        Request Expected(string op, Guid target = default, long epoch = 0) =>
            new(op, default, hello.Generation, hello.Client, target, epoch);

        // Only the request ID is unpredictable. Assert the exact control frame including
        // all optional properties, arrays, epoch, identity, generation and sequence number.
        async Task Exchange(Request expected, Reply reply)
        {
            var header = new byte[4];
            await server.ReadExactlyAsync(header, ct);
            var size = BinaryPrimitives.ReadInt32LittleEndian(header);
            Check(size is > 0 and <= 128 * 1024, expected.Op);
            var frame = new byte[size + 4];
            header.CopyTo(frame, 0);
            await server.ReadExactlyAsync(frame.AsMemory(4), ct);
            using var actual = new MemoryStream(frame);
            var request = await Wire.ReadRequestAsync(actual, ct);
            Check(request.RequestId != Guid.Empty && ids.Add(request.RequestId), expected.Op);
            using var reference = new MemoryStream();
            await Wire.SendAsync(reference, expected with { RequestId = request.RequestId, Sequence = ids.Count }, ct);
            Check(frame.SequenceEqual(reference.ToArray()), expected.Op);
            await Wire.SendAsync(server, reply with { RequestId = request.RequestId }, ct);
        }

        async Task ExchangeMalformedHistory(string serializedRows, TerminalHistoryPage page)
        {
            var header = new byte[4];
            await server.ReadExactlyAsync(header, ct);
            var size = BinaryPrimitives.ReadInt32LittleEndian(header);
            var frame = new byte[size + 4];
            header.CopyTo(frame, 0);
            await server.ReadExactlyAsync(frame.AsMemory(4), ct);
            using var input = new MemoryStream(frame);
            var request = await Wire.ReadRequestAsync(input, ct);
            Check(request.Op == TerminalHistoryPage.Operation && ids.Add(request.RequestId), "malformed history request");

            using var encoded = new MemoryStream();
            await Wire.SendAsync(encoded, hello with { RequestId = request.RequestId, History = page }, ct);
            var validFrame = encoded.ToArray();
            var json = Encoding.UTF8.GetString(validFrame, 4, validFrame.Length - 4);
            var validRows = page.Rows.Length == 0 ? "[]" : "[\"row\"]";
            json = json.Replace("\"Rows\":" + validRows, "\"Rows\":" + serializedRows, StringComparison.Ordinal);
            var payload = Encoding.UTF8.GetBytes(json);
            var malformed = new byte[payload.Length + 4];
            BinaryPrimitives.WriteInt32LittleEndian(malformed, payload.Length);
            payload.CopyTo(malformed, 4);
            await server.WriteAsync(malformed, ct);
        }

        async Task Denied(Task operation, Request request, string code, string? mapped = null)
        {
            await Exchange(request, hello with { Error = code });
            try { await operation; }
            catch (InvalidOperationException failure) when (failure.Message == (mapped ?? code)) { return; }
            throw new InvalidOperationException($"Expected refusal for {request.Op}.");
        }

        async Task Verify<T>(Func<Task<T>> send, Request request, Reply success, Func<T, bool> matches,
            string missing, params string[] errors)
        {
            var pending = send();
            await Exchange(request, success);
            Check(matches(await pending), request.Op);
            foreach (var error in errors) await Denied(send(), request, error);
            pending = send();
            await Exchange(request, hello);
            try { await pending; }
            catch (InvalidDataException failure) when (failure.Message == missing) { return; }
            throw new InvalidOperationException($"Expected missing payload for {request.Op}.");
        }

        const int columns = 97, rows = 31;
        const string profile = "pwsh", domain = "background", folder = @"C:\fixture";
        var id = Guid.NewGuid();
        var info = new SessionInfo(id, profile, 73, 123, 6, true, false);
        var created = hello with { Info = info };
        Request Create(string op) => Expected(op) with { Columns = columns, Rows = rows };
        var launch = new CliLaunchRequest("generic", @"C:\fixture\app.exe", false, null, null,
            123, DateTime.UnixEpoch, new string('A', 64), ["one", "two"], folder);
        var extension = new ExtensionControl(folder, new string('A', 64), new string('B', 64),
            ["session.open"], CapabilityId: "fixture.shell");

        Task<SessionInfo> StartCli(string? optional) => typed
            ? cliClient.SendAsync(new(launch, columns, rows, optional), ct)
            : client.CreateCliAsync(launch, columns, rows, optional, ct);
        Task<SessionInfo> StartProvider(string? optional) => typed
            ? providerClient.SendAsync(new(extension, columns, rows, optional), ct)
            : client.CreateExtensionSessionAsync(extension, columns, rows, ct, optional);
        var destination = new SshDestination("ssh.example", "fixture", 2222);
        Task<SessionInfo> StartSsh() => typed
            ? sshClient.SendAsync(new(destination, columns, rows), ct)
            : client.CreateSshAsync(destination, columns, rows, null, ct);

        await Verify(() => typed ? shellClient.SendAsync(new(profile, columns, rows), ct)
                : client.CreateAsync(profile, columns, rows, ct),
            Create("create") with { Text = profile }, created, value => value == info, "missing_session",
            "unsupported_shell", "session_limit", "shell_start_failed");
        await Verify(() => typed ? domainClient.SendAsync(new(profile, columns, rows, domain), ct)
                : client.CreateInDomainAsync(profile, columns, rows, domain, ct),
            Create("create.domain") with { Text = profile, Domain = domain }, created, value => value == info,
            "missing_session", "invalid_domain", "session_limit");
        foreach (var optional in new string?[] { null, domain })
        {
            await Verify(() => typed ? folderClient.SendAsync(new(profile, columns, rows, folder, optional), ct)
                    : client.CreateInFolderAsync(profile, columns, rows, folder, optional, ct),
                Create("create.folder") with { Text = profile, Domain = optional, WorkingDirectory = folder },
                created, value => value == info, "missing_session", "invalid_working_directory", "working_directory_unavailable");
            await Verify(() => StartCli(optional),
                Create("create.cli") with { Cli = launch, Domain = optional }, created, value => value == info,
                "missing_session", "invalid_cli_launch", "cli_approval_changed");
            await Verify(() => StartProvider(optional),
                Create("create.extension") with { Extension = extension, Domain = optional },
                created, value => value == info, "missing_session", "invalid_extension_request", "extension_provider_unavailable");
        }
        var history = Expected(TerminalHistoryPage.Operation, id, 6) with { Text = "42/100/100" };
        foreach (var refusal in new[] { "unknown_op", "invalid_epoch" })
            await Denied(client.ReadHistoryAsync(id, 6, 42, 100, 100, ct), history, refusal);

        var resources = TerminalResourceSnapshot.Unsupported with
        {
            RequestedCpuBasisPoints = ResourceReading<int>.Known(500),
            LocalCpuBasisPoints = ResourceReading<int>.Known(375),
            AncestorCpuBasisPoints = new(ResourceReadingState.Unconfigured, null),
            TotalCpuTime100ns = new(ResourceReadingState.Unknown, null)
        };
        var readings = hello with { Resources = resources };
        Task<TerminalResourceSnapshot> SetLimits(TerminalJobLimits value) => typed
            ? limitsClient.SendAsync(new(id, 6, value), ct)
            : client.SetLimitsAsync(id, 6, value, ct);
        await Verify(() => typed ? usageClient.SendAsync(new(id), ct) : client.ReadResourcesAsync(id, ct), Expected("resources", id),
            readings, value => value == resources && value.CurrentJobCommitBytes.State == ResourceReadingState.Unknown,
            "missing_resources", "not_attached", "unknown_op");
        var current = resources with { CurrentJobCommitBytes = ResourceReading<ulong>.Known(16UL << 20) };
        foreach (var value in new[] { TerminalJobLimits.None, TerminalJobLimits.Economical, TerminalJobLimits.None with { Processes = 32 } })
            await Verify(() => SetLimits(value),
                Expected("resources.limits", id, 6) with { Limits = value }, hello with { Resources = current }, result => result == current,
                "missing_resources", "limits_unavailable", "stale_epoch", "observer", "session_exited");
        foreach (var value in new[] { new TerminalJobLimits(0, null, null), new TerminalJobLimits(4001, null, null) })
            await Denied(SetLimits(value),
                Expected("resources.limits", id, 6) with { Limits = value }, "invalid_limits");

        // A budget trusts the origin and the ceiling, so a reply that cannot be true is refused.
        var capped = current with { Origin = LimitOrigin.Extension, Ceiling = new(200, 128UL << 20, 1) };
        foreach (var (value, accepted) in new[]
        {
            (capped, true), (current with { Origin = LimitOrigin.Agent }, true),
            (current with { Origin = LimitOrigin.Extension }, false), (capped with { Origin = LimitOrigin.Agent }, false),
            (capped with { Ceiling = new(0, null, null) }, false), (current with { Origin = (LimitOrigin)3 }, false)
        })
        {
            var pending = typed ? usageClient.SendAsync(new(id), ct) : client.ReadResourcesAsync(id, ct);
            await Exchange(Expected("resources", id), hello with { Resources = value });
            try { Check(await pending == value && accepted, "resources origin"); }
            catch (InvalidDataException failure) when (failure.Message == "invalid_resources" && !accepted) { }
        }

        var domains = hello with { RootSlotLimit = 8, RootReservedSlots = 3, Domains = [new(domain, 4, 2, 4)] };
        bool Matches(TerminalDomainsSnapshot snapshot) =>
            snapshot.RootSlotLimit == 8 && snapshot.RootReservedSlots == 3 && snapshot.Domains.SequenceEqual(domains.Domains!);
        await Verify(() => typed ? domainsClient.SendAsync(new(), ct) : client.ReadDomainsAsync(ct), Expected("domains"), domains, Matches,
            "missing_domains", "unknown_op");
        await Verify(() => typed ? slotsClient.SendAsync(new(id, 6, domain, 4), ct)
                : client.SetDomainLimitAsync(id, 6, domain, 4, ct),
            Expected("domains.limit", id, 6) with { Text = "4", Domain = domain }, domains, Matches,
            "missing_domains", "domain_mismatch", "domain_limit_in_use", "invalid_domain_limit", "observer", "stale_epoch");

        var api = typed ? "typed" : "direct";
        Console.WriteLine($"PASS {api} creation and resource control frames ({ids.Count})");

        await Verify(StartSsh, Create("create.ssh") with { Ssh = destination },
            created, value => value == info, "missing_session");
        IClient<CreateAgentSession, SessionInfo> agentClient = client;
        IClient<CreateAgentShell, SessionInfo> agentShellClient = client;
        IClient<ListSessionProfiles, SessionProfile[]> profilesClient = client;
        var profileId = Guid.NewGuid();
        var agentLaunch = launch with { ProviderId = "claude", Arguments = [] };
        Task<SessionInfo> StartAgent() => agentClient.SendAsync(
            new(profileId, agentLaunch, AgentStartMode.Resume, columns, rows, "conversation", domain), ct);
        Task<SessionInfo> StartAgentShell() => agentShellClient.SendAsync(new(profileId, profile, columns, rows, folder), ct);

        async Task Sent(Task<SessionInfo> pending, Request request)
        {
            await Exchange(request, created);
            Check(await pending == info, request.Op);
        }
        await Sent(StartAgent(), Create("create.agent") with
        {
            Agent = new(profileId, AgentStartMode.Resume, "conversation"), Cli = agentLaunch, Domain = domain
        });
        await Sent(StartAgentShell(), Create("create.agent.shell") with
        {
            Agent = new(profileId), Text = profile, WorkingDirectory = folder
        });
        var mapping = new SessionProfile(id, profileId);
        var listing = profilesClient.SendAsync(new(), ct);
        await Exchange(Expected("agent.sessions"), hello with { Profiles = [mapping] });
        Check((await listing).Single() == mapping, "agent.sessions");

        IClient<ListSessionPrograms, SessionProgram[]> programsClient = client;
        var program = new SessionProgram(id, new(ProgramState.Blocked, ProgramBlock.Permission, 40, "claude", 7));
        var programs = programsClient.SendAsync(new(), ct);
        await Exchange(Expected("terminal.programs"), hello with { Programs = [program] });
        Check((await programs).Single() == program, "terminal.programs");
        IClient<ReadSessionEnd, SessionEndAnswer> endClient = client;
        var end = new SessionEnd(id, "cmd", SessionEndReason.Exited, 3, 1000, null);
        var asked = endClient.SendAsync(new(id), ct);
        await Exchange(Expected("terminal.end", id), hello with { End = new(end) });
        Check((await asked).End == end, "terminal.end");
        IClient<ReadSessionPrompts, TerminalPrompts> promptsClient = client;
        var marked = new TerminalPrompts(9, 4, [1, 5], @"C:\work", false);
        var prompts = promptsClient.SendAsync(new(id), ct);
        await Exchange(Expected("terminal.prompts", id), hello with { Prompts = marked });
        var got = await prompts;
        Check(got.Rows.SequenceEqual(marked.Rows) && got with { Rows = marked.Rows } == marked, "terminal.prompts");
        var forged = promptsClient.SendAsync(new(id), ct);
        await Exchange(Expected("terminal.prompts", id), hello with { Prompts = marked with { Rows = [5, 1] } });
        try
        {
            await forged;
            throw new InvalidOperationException("unordered prompt rows accepted");
        }
        catch (InvalidDataException) { }
        IClient<ReadSessionIdle, SessionIdle> idleClient = client;
        IClient<EndIdleSession, SessionAcknowledgement> endIdleClient = client;
        foreach (var answer in new bool?[] { true, false, null })
        {
            var idle = idleClient.SendAsync(new(id), ct);
            await Exchange(Expected("terminal.idle", id), hello with { Idle = new(answer) });
            Check((await idle).Idle == answer, "terminal.idle");
        }
        var unanswered = idleClient.SendAsync(new(id), ct);
        await Exchange(Expected("terminal.idle", id), hello);
        try
        {
            await unanswered;
            throw new InvalidOperationException("A reply without an answer was read as one.");
        }
        catch (InvalidDataException failure) when (failure.Message == "missing_session_idle") { }
        var ended = endIdleClient.SendAsync(new(id, 6), ct);
        await Exchange(Expected("close.idle", id, 6), hello);
        await ended;
        await Denied(endIdleClient.SendAsync(new(id, 6), ct), Expected("close.idle", id, 6), "session_busy");

        (string Json, string[] Rows) malformedRows = typed
            ? ("[null]", new[] { "row" })
            : ("null", Array.Empty<string>());
        var malformed = client.ReadHistoryAsync(id, 6, 42, 100, 100, ct);
        await ExchangeMalformedHistory(malformedRows.Json, new(42, 200, 0, malformedRows.Rows, false));
        try
        {
            await malformed;
            throw new InvalidOperationException("Malformed history rows accepted.");
        }
        // Rows that do not parse at all are a broken exchange; rows that parse but are wrong are rejected data.
        catch (Exception failure) when (typed
            ? failure is InvalidDataException { Message: "invalid_history_page" }
            : failure is SessionConnectionException { InnerException: System.Text.Json.JsonException }) { }

        Check(!data.IsConnected, "control lane");
        Console.WriteLine($"PASS {api} agent, program, prompt and history replies");
    }

    private static void Check(bool success, string operation)
    {
        if (!success) throw new InvalidOperationException($"Unexpected control exchange for {operation}.");
    }
}
