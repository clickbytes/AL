using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Session.Transport;
using Modules;

internal static class ControlCompatibilityChecks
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
        var name = $"al-compatibility-{Guid.NewGuid():N}";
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
            (typeof(SetSessionCpuLimit), typeof(TerminalResourceSnapshot)),
            (typeof(ListAdmissionDomains), typeof(TerminalDomainsSnapshot)),
            (typeof(SetDomainSlotLimit), typeof(TerminalDomainsSnapshot)),
            (typeof(CreateAgentSession), typeof(SessionInfo)), (typeof(CreateAgentShell), typeof(SessionInfo)),
            (typeof(ListSessionProfiles), typeof(SessionProfile[])),
            (typeof(ListSessionPrograms), typeof(SessionProgram[])),
            (typeof(ReadSessionPrompts), typeof(TerminalPrompts))
        }), "client route contracts");
        IClient<CreateShell, SessionInfo> shellClient = client;
        IClient<CreateDomainShell, SessionInfo> domainClient = client;
        IClient<CreateFolderShell, SessionInfo> folderClient = client;
        IClient<CreateCliSession, SessionInfo> cliClient = client;
        IClient<CreateProviderSession, SessionInfo> providerClient = client;
        IClient<CreateSshSession, SessionInfo> sshClient = client;
        IClient<ReadSessionResources, TerminalResourceSnapshot> usageClient = client;
        IClient<SetSessionCpuLimit, TerminalResourceSnapshot> cpuClient = client;
        IClient<ListAdmissionDomains, TerminalDomainsSnapshot> domainsClient = client;
        IClient<SetDomainSlotLimit, TerminalDomainsSnapshot> slotsClient = client;

        Request Expected(string op, Guid target = default, long epoch = 0) =>
            new(op, default, hello.Generation, hello.Client, target, epoch);

        // Only the request ID is unpredictable. Assert the exact v1 control frame including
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

        async Task Respond(Request request, Reply reply)
        {
            if (request.Op == "create.cli")
                await Exchange(Expected("cli.capabilities"), hello with { CliVersion = 1 });
            if (request.Op == "create.extension")
                await Exchange(Expected("extensions.providers"), hello with { Extension = new(1) });
            if (request.Op == "create.ssh")
                await Exchange(Expected("ssh.capabilities"), hello with { SshVersion = 1 });
            await Exchange(request, reply);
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
            await Respond(request, hello with { Error = code });
            try { await operation; }
            catch (InvalidOperationException failure) when (failure.Message == (mapped ?? code)) { return; }
            throw new InvalidOperationException($"Expected refusal for {request.Op}.");
        }

        async Task Verify<T>(Func<Task<T>> send, Request request, Reply success, Func<T, bool> matches,
            string missing, params string[] errors)
        {
            var pending = send();
            await Respond(request, success);
            Check(matches(await pending), request.Op);
            foreach (var error in errors) await Denied(send(), request, error);
            pending = send();
            await Respond(request, hello);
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
        foreach (var refusal in new[] { "unknown_op", "invalid_session" })
        {
            await Denied(StartCli(null),
                Expected("cli.capabilities"), refusal, "cli_unavailable");
            await Denied(StartProvider(null),
                Expected("extensions.providers"), refusal, "extension_provider_unavailable");
        }

        var history = Expected(TerminalHistoryPage.Operation, id, 6) with { Text = "42/100/100" };
        var unsupported = client.ReadHistoryAsync(id, 6, 42, 100, 100, ct);
        await Exchange(history, hello with { Error = "unknown_op" });
        Check(await unsupported is null, "unsupported history");

        var legacy = client.ReadHistoryAsync(id, 6, 42, 100, 100, ct);
        await Exchange(history, hello with { Error = "invalid_epoch" });
        await Exchange(Expected("list"), hello with { Sessions = [info] });
        Check(await legacy is null, "legacy history epoch validation");

        var stale = client.ReadHistoryAsync(id, 6, 42, 100, 100, ct);
        await Exchange(history, hello with { Error = "invalid_epoch" });
        await Exchange(Expected("list"), hello with { Sessions = [info with { Epoch = 7 }, info with { Id = Guid.NewGuid() }] });
        try
        {
            await stale;
            throw new InvalidOperationException("Stale history target accepted.");
        }
        catch (InvalidOperationException failure) when (failure.Message == "invalid_epoch") { }

        var resources = TerminalResourceSnapshot.Unsupported with
        {
            RequestedCpuBasisPoints = ResourceReading<int>.Known(500),
            LocalCpuBasisPoints = ResourceReading<int>.Known(375),
            AncestorCpuBasisPoints = new(ResourceReadingState.Unconfigured, null),
            TotalCpuTime100ns = new(ResourceReadingState.Unknown, null)
        };
        var readings = hello with { Resources = resources };
        Task<TerminalResourceSnapshot> SetCpu(int value) => typed
            ? cpuClient.SendAsync(new(id, 6, value), ct)
            : client.SetCpuLimitAsync(id, 6, value, ct);
        await Verify(() => typed ? usageClient.SendAsync(new(id), ct) : client.ReadResourcesAsync(id, ct), Expected("resources", id),
            readings, value => value == resources && value.CurrentJobCommitBytes.State == ResourceReadingState.Unknown,
            "missing_resources", "not_attached", "unknown_op");
        var current = resources with { CurrentJobCommitBytes = ResourceReading<ulong>.Known(16UL << 20) };
        foreach (var (value, text) in new[] { (1, "1"), (500, "500") })
            await Verify(() => SetCpu(value),
                Expected("resources.cpu", id, 6) with { Text = text }, hello with { Resources = current }, result => result == current,
                "missing_resources", "cpu_limit_unavailable", "stale_epoch", "observer", "session_exited");
        foreach (var (value, text) in new[] { (0, "0"), (501, "501") })
            await Denied(SetCpu(value),
                Expected("resources.cpu", id, 6) with { Text = text }, "invalid_cpu_limit");

        var domains = hello with { RootSlotLimit = 8, RootReservedSlots = 3, Domains = [new(domain, 4, 2, 4)] };
        bool Matches(TerminalDomainsSnapshot snapshot) =>
            snapshot.RootSlotLimit == 8 && snapshot.RootReservedSlots == 3 && snapshot.Domains.SequenceEqual(domains.Domains!);
        await Verify(() => typed ? domainsClient.SendAsync(new(), ct) : client.ReadDomainsAsync(ct), Expected("domains"), domains, Matches,
            "missing_domains", "unknown_op");
        await Verify(() => typed ? slotsClient.SendAsync(new(id, 6, domain, 4), ct)
                : client.SetDomainLimitAsync(id, 6, domain, 4, ct),
            Expected("domains.limit", id, 6) with { Text = "4", Domain = domain }, domains, Matches,
            "missing_domains", "domain_mismatch", "domain_limit_in_use", "invalid_domain_limit", "observer", "stale_epoch");

        Check(ids.Count == 86, $"M0 frame count before capability probes: expected 86, got {ids.Count}");
        var api = typed ? "typed" : "legacy";
        Console.WriteLine($"PASS v1 {api} creation and resource compatibility matrix ({ids.Count} control frames)");

        await Verify(StartSsh, Create("create.ssh") with { Ssh = destination },
            created, value => value == info, "missing_session");
        var oldHostFrames = ids.Count;
        var unsupportedSsh = StartSsh();
        await Exchange(Expected("ssh.capabilities"), hello with { Error = "unknown_op" });
        try
        {
            await unsupportedSsh;
            throw new InvalidOperationException("Older host accepted SSH creation.");
        }
        catch (NotSupportedException) { }
        Check(ids.Count == oldHostFrames + 1, "older host must reject SSH before create.ssh");

        async Task Unsupported(Task operation, string query, Reply reply, string code)
        {
            await Exchange(Expected(query), reply);
            try { await operation; }
            catch (InvalidOperationException failure) when (failure.Message == code) { return; }
            throw new InvalidOperationException($"Unexpected approval for {query}.");
        }
        foreach (var reply in new[] { hello, hello with { CliVersion = 2, Extension = new(2) } })
        {
            await Unsupported(StartCli(null), "cli.capabilities", reply, "cli_unavailable");
            await Unsupported(StartProvider(null), "extensions.providers", reply, "extension_provider_unavailable");
        }

        await Denied(StartProvider(null), Expected("extensions.providers"),
            SessionErrorCodes.ExtensionsDisabled, SessionErrorCodes.ExtensionProviderUnavailable);
        var beforeAgents = ids.Count;
        // Agent requests reach only a host that advertises them.
        IClient<CreateAgentSession, SessionInfo> agentClient = client;
        IClient<CreateAgentShell, SessionInfo> agentShellClient = client;
        IClient<ListSessionProfiles, SessionProfile[]> profilesClient = client;
        var profileId = Guid.NewGuid();
        var agentLaunch = launch with { ProviderId = "claude", Arguments = [] };
        Task<SessionInfo> StartAgent() => agentClient.SendAsync(
            new(profileId, agentLaunch, AgentStartMode.Resume, columns, rows, "conversation", domain), ct);
        Task<SessionInfo> StartAgentShell() => agentShellClient.SendAsync(new(profileId, profile, columns, rows, folder), ct);

        async Task Capable(Task<SessionInfo> pending, Request request)
        {
            await Exchange(Expected("agent.capabilities"), hello with { AgentVersion = 1 });
            await Exchange(request, created);
            Check(await pending == info, request.Op);
        }
        await Capable(StartAgent(), Create("create.agent") with
        {
            Agent = new(profileId, AgentStartMode.Resume, "conversation"), Cli = agentLaunch, Domain = domain
        });
        await Capable(StartAgentShell(), Create("create.agent.shell") with
        {
            Agent = new(profileId), Text = profile, WorkingDirectory = folder
        });
        var mapping = new SessionProfile(id, profileId);
        var listing = profilesClient.SendAsync(new(), ct);
        await Exchange(Expected("agent.capabilities"), hello with { AgentVersion = 1 });
        await Exchange(Expected("agent.sessions"), hello with { Profiles = [mapping] });
        Check((await listing).Single() == mapping, "agent.sessions");

        foreach (var older in new[] { hello, hello with { AgentVersion = 2 }, hello with { Error = "unknown_op" },
            hello with { Error = "invalid_session" } })
        {
            await Unsupported(StartAgent(), "agent.capabilities", older, "agent_unavailable");
            await Unsupported(StartAgentShell(), "agent.capabilities", older, "agent_unavailable");
            var empty = profilesClient.SendAsync(new(), ct);
            await Exchange(Expected("agent.capabilities"), older);
            Check((await empty).Length == 0, "an older host has no profiles");
        }

        var agentFrames = ids.Count - beforeAgents;

        IClient<ListSessionPrograms, SessionProgram[]> programsClient = client;
        var beforePrograms = ids.Count;
        var program = new SessionProgram(id, new(ProgramState.Blocked, ProgramBlock.Permission, 40, "claude", 7));
        var programs = programsClient.SendAsync(new(), ct);
        await Exchange(Expected("terminal.programs"), hello with { Programs = [program] });
        Check((await programs).Single() == program, "terminal.programs");
        foreach (var older in new[] { "unknown_op", "invalid_session" })
        {
            var unknown = programsClient.SendAsync(new(), ct);
            await Exchange(Expected("terminal.programs"), hello with { Error = older });
            Check((await unknown).Length == 0, "an older host reports no states");
        }
        agentFrames += ids.Count - beforePrograms;

        IClient<ReadSessionPrompts, TerminalPrompts> promptsClient = client;
        var beforePrompts = ids.Count;
        var marked = new TerminalPrompts(9, 4, [1, 5], @"C:\work", false);
        var prompts = promptsClient.SendAsync(new(id), ct);
        await Exchange(Expected("terminal.prompts", id), hello with { Prompts = marked });
        var got = await prompts;
        Check(got.Rows.SequenceEqual(marked.Rows) && got with { Rows = marked.Rows } == marked, "terminal.prompts");
        foreach (var older in new[] { "unknown_op", "invalid_session", "wrong_channel" })
        {
            var unknown = promptsClient.SendAsync(new(id), ct);
            await Exchange(Expected("terminal.prompts", id), hello with { Error = older });
            Check(await unknown == TerminalPrompts.None, "an older host reports no prompts");
        }
        var forged = promptsClient.SendAsync(new(id), ct);
        await Exchange(Expected("terminal.prompts", id), hello with { Prompts = marked with { Rows = [5, 1] } });
        try
        {
            await forged;
            throw new InvalidOperationException("unordered prompt rows accepted");
        }
        catch (InvalidDataException) { }
        agentFrames += ids.Count - beforePrompts;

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

        Check(ids.Count - agentFrames == 97, $"control frame count including SSH compatibility probes and malformed history: expected 97, got {ids.Count - agentFrames}");
        Check(!data.IsConnected, "control lane");
        Console.WriteLine($"PASS {api} missing and unsupported capability replies prevent creation");
    }

    private static void Check(bool success, string operation)
    {
        if (!success) throw new InvalidOperationException($"Unexpected v1 control exchange for {operation}.");
    }
}
