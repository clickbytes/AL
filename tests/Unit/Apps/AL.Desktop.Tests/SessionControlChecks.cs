using AL.Desktop;
using AL.Session.Contracts;
using AL.Session.Transport;

/// <summary>What the parts of the session controller do with late, lost and refused replies.</summary>
internal static class SessionControlChecks
{
    private static readonly SessionInfo Listed = new(Guid.NewGuid(), "cmd", 123, 456, 1, false, false);
    private static readonly TerminalFrame Screen = new(0, 80, 24, 0, 0, true, false, false, [], []);

    internal static async Task RunAsync()
    {
        await OldConnectionRepliesAreDroppedAsync();
        await OldEndOfTheShownTerminalIsDroppedAsync();
        await LostConnectionIsReportedOnceAsync();
        await RefusedLaunchChangesNothingAsync();
    }

    // Each reply arrives after its connection was given up.
    private static async Task OldConnectionRepliesAreDroppedAsync()
    {
        var other = Listed with { Id = Guid.NewGuid() };
        // The list, and what comes with it.
        await LateAsync(attached: false, async (controller, late, ct) =>
        {
            await late("list", controller.RefreshListAsync(), reply => reply with { Sessions = [other] });
            Check(controller.Sessions.SequenceEqual([Listed]), "An old list replaced the current one.");
        });
        await LateAsync(attached: false, async (controller, late, ct) =>
        {
            var reading = controller.TryReadSessionProfilesAsync();
            await late("agent.sessions", reading,
                reply => reply with { Profiles = [new(Listed.Id, Guid.NewGuid())] });
            Check(await reading is null, "Old accounts were returned.");
        });
        await LateAsync(attached: false, async (controller, late, ct) =>
        {
            await late("attach", controller.AttachAsync(Listed.Id), reply => reply with { Info = Listed });
            Check(controller.Current is null, "An old attach was applied.");
        });
        await LateAsync(attached: false, async (controller, late, ct) =>
        {
            var reading = controller.ReadIdleAsync(Listed.Id);
            await late("terminal.idle", reading, reply => reply with { Idle = new(true) });
            Check(await reading is null, "An old idle state was returned.");
        });
        await LateAsync(attached: false, async (controller, late, ct) =>
        {
            var reading = controller.ReadEndAsync(Listed.Id);
            var end = new SessionEnd(Listed.Id, "cmd", SessionEndReason.Exited, 1, 100, null);
            await late("terminal.end", reading, reply => reply with { End = new(end) });
            Check(await reading is null, "An old end was returned.");
        });
        await LateAsync(attached: true, async (controller, late, ct) =>
        {
            var reading = controller.ReadHistoryAsync(0, 0);
            await late(TerminalHistoryPage.Operation, reading,
                reply => reply with { History = new(0, 0, 0, [], false) });
            Check(await reading is null, "Old history was returned.");
        });
        await LateAsync(attached: true, async (controller, late, ct) =>
        {
            var reading = controller.ReadPromptsAsync();
            await late("terminal.prompts", reading, reply => reply with { Prompts = TerminalPrompts.None });
            Check(await reading is null, "Old prompts were returned.");
        });
        Console.WriteLine("PASS a reply of an old connection is dropped by the list, the attachment and each read");
    }

    // The shown terminal ends, and its connection is given up before the host has said how.
    private static async Task OldEndOfTheShownTerminalIsDroppedAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = limit.Token;
        using var peer = new SessionReconnectChecks.Peer(Guid.NewGuid());
        var host = new SessionConnection(token => peer.OpenAsync(null, token));
        await using var controller = new SessionController(host);
        await ConnectAsync(controller, peer, attached: true, ct);
        var told = 0;
        controller.TerminalEnded += _ => told++;
        await peer.ViewAsync(Listed with { Exited = true }, Screen, ct);
        var request = await peer.ReceiveAsync("terminal.end", ct);
        host.Disconnect();
        await peer.AnswerAsync(request, ct, reply => reply with { End = new(null) });
        // Takes its turn after the handling of the end.
        await controller.ReadEndAsync(Listed.Id).WaitAsync(ct);
        Check(told == 0, "The end of a terminal was told from an old connection.");
        Console.WriteLine("PASS the end of a terminal is not told from an old connection");
    }

    private static async Task LateAsync(bool attached, Func<SessionController,
        Func<string, Task, Func<Reply, Reply>, Task>, CancellationToken, Task> check)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = limit.Token;
        using var peer = new SessionReconnectChecks.Peer(Guid.NewGuid());
        var host = new SessionConnection(token => peer.OpenAsync(null, token));
        await using var controller = new SessionController(host);
        await ConnectAsync(controller, peer, attached, ct);
        await check(controller, async (op, pending, fill) =>
        {
            var request = await peer.ReceiveAsync(op, ct);
            host.Disconnect();
            await peer.AnswerAsync(request, ct, fill);
            await pending.WaitAsync(ct);
        }, ct);
    }

    private static async Task ConnectAsync(SessionController controller, SessionReconnectChecks.Peer peer,
        bool attached, CancellationToken ct)
    {
        var connecting = controller.StartAsync();
        await peer.InventoryAsync(Listed, ct);
        await connecting.WaitAsync(ct);
        if (!attached) return;
        var attaching = controller.AttachAsync(Listed.Id);
        await peer.ReplyAsync(await peer.ReceiveAsync("attach", ct), ct, session: Listed);
        await attaching.WaitAsync(ct);
    }

    private static async Task LostConnectionIsReportedOnceAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = limit.Token;
        using var peer = new SessionReconnectChecks.Peer(Guid.NewGuid());
        var opens = 0;
        await using var controller = new SessionController(new SessionConnection(token => ++opens == 1
            ? peer.OpenAsync(null, token)
            : throw new AL.Session.Client.SessionProtocolException(SessionErrorCodes.HostBusy)));
        await ConnectAsync(controller, peer, attached: true, ct);
        var failures = new List<string>();
        controller.Reported += (text, _, _) => failures.Add(text);

        var prompts = controller.ReadPromptsAsync();
        var history = controller.ReadHistoryAsync(0, 0);
        var resources = controller.ReadResourcesAsync(Listed.Id, null, null, ct);
        await peer.ReceiveAsync("terminal.prompts", ct);
        peer.Dispose();

        Check(await prompts.WaitAsync(ct) is null && await history.WaitAsync(ct) is null,
            "A read of the lost host returned an answer.");
        try
        {
            await resources.WaitAsync(ct);
            throw new Exception("A read of the lost host succeeded.");
        }
        catch (InvalidOperationException) { }
        Check(opens == 2 && !controller.Connected && controller.Current is null, "The lost host was not given up.");
        Check(failures.SequenceEqual([SessionFailure.DescribeProtocol(SessionErrorCodes.HostBusy)]),
            "Three calls on a lost host did not report once: " + string.Join(" | ", failures));
        Console.WriteLine("PASS a lost connection is reported once when three calls fail together");
    }

    private static async Task RefusedLaunchChangesNothingAsync()
    {
        // The launch reads the settings. An instance of its own keeps the check away from the real ones.
        var previous = Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE");
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", Guid.NewGuid().ToString("D"));
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var ct = limit.Token;
            using var peer = new SessionReconnectChecks.Peer(Guid.NewGuid());
            await using var controller = new SessionController(new SessionConnection(token => peer.OpenAsync(null, token)));
            await ConnectAsync(controller, peer, attached: true, ct);
            var drawn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            controller.Changed += () => { if (controller.Frame is not null) drawn.TrySetResult(); };
            await peer.ViewAsync(Listed, Screen, ct);
            await drawn.Task.WaitAsync(ct);
            var (current, frame, sessions, activation) =
                (controller.Current, controller.Frame, controller.Sessions, controller.Activation);

            var creating = controller.CreateAsync("cmd", (80, 24), keepTabs: true);
            await peer.ReplyAsync(await peer.ReceiveAsync("create", ct), ct, error: SessionErrorCodes.SessionLimit);

            Check(await creating.WaitAsync(ct) is null, "A refused launch returned a terminal.");
            Check(controller.Current == current && controller.Frame == frame && controller.Sessions == sessions &&
                controller.Activation == activation && controller.Connected && !controller.Busy,
                "A refused launch changed what is shown.");
            Check(controller.Message == SessionFailure.DescribeProtocol(SessionErrorCodes.SessionLimit),
                "A refused launch did not say why.");
            Console.WriteLine("PASS a launch that the host refuses changes nothing that is shown");
        }
        finally { Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", previous); }
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
