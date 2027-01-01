using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost;
using AL.SessionHost.Tests;

internal sealed class CreationChecks
{
    private readonly Guid generation = Guid.NewGuid();
    private readonly Guid client = Guid.NewGuid();
    private readonly FakeProvider provider = new();
    private readonly SessionDirectory directory;
    private readonly CancellationToken ct;

    private CreationChecks(CancellationToken ct, Func<Guid>? nextSessionId = null)
    {
        this.ct = ct;
        directory = new SessionDirectory(provider, nextSessionId: nextSessionId);
    }

    internal static async Task RunAsync()
    {
        CheckSshValidation();
        await CheckSshCreationAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await new CreationChecks(limit.Token).LastSlotAsync();
        await new CreationChecks(limit.Token).SharedBudgetAsync();
        await new CreationChecks(limit.Token).StartFailureAsync();
        var duplicate = Guid.NewGuid();
        await new CreationChecks(limit.Token, () => duplicate).CloseAndReapAsync();
        await new CreationChecks(limit.Token).CloseWithFailedCleanupAsync();
        await new CreationChecks(limit.Token).CloseWithFailedStopAsync(drainFailed: false);
        await new CreationChecks(limit.Token).CloseWithFailedStopAsync(drainFailed: true);
        Console.WriteLine("PASS 32/64 local, last slot 1/2, background 16/32, rollback, disconnect and concurrent reap");
        await new CreationChecks(limit.Token, () => duplicate).CollisionAsync();
        await new CreationChecks(limit.Token).CancelledAfterStartAsync();
        await new CreationChecks(limit.Token).FailedDisposalAsync();
        Console.WriteLine("PASS session ID collision, cancellation after start and single rollback after failed disposal");
    }

    private static async Task CheckSshCreationAsync()
    {
        var provider = new FakeProvider();
        var directory = new SessionDirectory(provider, sshExecutable: () => @"C:\Windows\System32\OpenSSH\ssh.exe");
        var generation = Guid.NewGuid();
        var client = Guid.NewGuid();
        var request = new Request("create.ssh", Guid.NewGuid(), generation, client,
            Columns: 100, Rows: 35, Domain: "background", Ssh: new("jumpbox", "alice", 2222));
        var reply = await directory.HandleAsync(request, new(request.RequestId, generation, client), false, CancellationToken.None);
        Check(reply is { Error: null, Info: not null } && provider.Executable == @"C:\Windows\System32\OpenSSH\ssh.exe" &&
              provider.Arguments is ["-l", "alice", "-p", "2222", "--", "jumpbox"] &&
              provider.WorkingDirectory == Environment.SystemDirectory,
            "SSH request launches through the normal admitted terminal provider");
        provider.Opened.Single().ProcessExited = true;
        provider.Opened.Single().ExitCode = 255;
        var endedRequest = new Request("read", Guid.NewGuid(), generation, client, reply.Info!.Id);
        var ended = await directory.HandleAsync(endedRequest,
            new(endedRequest.RequestId, generation, client), true, CancellationToken.None);
        Check(ended is { Error: null, Signals: not null, Frame: not null, Info.Exited: true },
            "SSH read preserves the final frame");
        await directory.ReapAsync(all: true);
        Check(directory.Empty && provider.Opened.Single().Disposals == 1, "SSH session lifecycle releases terminal");
    }

    private static void CheckSshValidation()
    {
        Check(SshDestination.IsValidShape(new("devbox")) && SshDestination.IsValidShape(new("2001:db8::1", "al", 2222)) &&
              SshDestination.IsValidShape(new("[2001:db8::1]")) && SshDestination.IsValidShape(new("192.0.2.10")),
            "valid SSH aliases and addresses accepted");
        Check(!SshDestination.IsValidShape(new("-oProxyCommand=bad")) && !SshDestination.IsValidShape(new("host\n")) &&
              !SshDestination.IsValidShape(new("host", Port: 0)) && !SshDestination.IsValidShape(new("host", User: "bad user")) &&
              !SshDestination.IsValidShape(new("host", User: "-oProxyCommand=x")),
            "SSH options, controls and invalid fields rejected");
        var request = new Request("create.ssh", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Columns: 80, Rows: 24, Ssh: new("host"));
        Check(CommandPolicy.Check(request, false) is null &&
              CommandPolicy.Check(request with { Ssh = new("-oProxyCommand=x") }, false) == SessionErrorCodes.InvalidCliLaunch &&
              CommandPolicy.Check(request with { Ssh = null }, false) == SessionErrorCodes.InvalidCliLaunch,
            "SSH request host validation enforced");
    }

    private Request New(string op, Guid id = default, long epoch = 0) =>
        new(op, Guid.NewGuid(), generation, client, id, epoch);

    private Request Create(string? domain = null) =>
        New(domain is null ? "create" : "create.domain") with { Domain = domain, Text = "fake", Columns = 80, Rows = 24 };

    private Task<Reply> Send(Request request, CancellationToken? token = null) =>
        directory.HandleAsync(request, new(request.RequestId, generation, client), false, token ?? ct);

    private async Task CheckSlotsAsync(int local, int background)
    {
        var state = await Send(New("domains"));
        Check(state is { Error: null, RootSlotLimit: 32 } && state.RootReservedSlots == local + background &&
              state.Domains!.Single(item => item.Id == "local").ReservedSlots == local &&
              state.Domains!.Single(item => item.Id == "background").ReservedSlots == background,
            $"expected {local} local and {background} background reservations");
    }

    private async Task<SessionInfo[]> RaceAsync(int attempts, int expected, int local, int background, string? domain = null)
    {
        var before = provider.Opened.Count;
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var decided = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int remaining = attempts, started = 0;
        void Arrived()
        {
            if (Interlocked.Decrement(ref remaining) == 0) decided.TrySetResult();
        }

        // Every request must reach the provider or be refused before any new terminal can publish.
        provider.BeforeStart = token =>
        {
            Interlocked.Increment(ref started);
            Arrived();
            return release.Task.WaitAsync(token);
        };
        async Task<Reply> AttemptAsync()
        {
            await start.Task;
            var reply = await Send(Create(domain));
            if (reply.Error is not null) Arrived();
            return reply;
        }

        var requests = Enumerable.Range(0, attempts).Select(_ => AttemptAsync()).ToArray();
        start.SetResult();
        try
        {
            await decided.Task.WaitAsync(ct);
            Check(started == expected, "refused attempts must not reach provider");
            await CheckSlotsAsync(local, background);
            Check((await Send(New("list"))).Sessions!.Length == local + background - expected,
                "pending reservations must not be listed");
        }
        finally
        {
            release.TrySetResult();
            provider.BeforeStart = null;
        }

        var replies = await Task.WhenAll(requests).WaitAsync(ct);
        var accepted = replies.Where(r => r is { Error: null, Info.CanWrite: true }).Select(r => r.Info!).ToArray();
        Check(accepted.Length == expected && accepted.DistinctBy(s => s.Id).Count() == expected &&
              replies.Count(r => r is { Error: "session_limit", Info: null }) == attempts - expected &&
              provider.Opened.Count == before + expected, "exact admission and terminal counts");
        await CheckSlotsAsync(local, background);
        return accepted;
    }

    private async Task LastSlotAsync()
    {
        var winners = await RaceAsync(64, 32, 32, 0);
        Check((await Send(Create())).Error == "session_limit" && provider.Opened.Count == 32,
            "33rd start must be refused");
        Check((await Send(New("close", winners[0].Id, winners[0].Epoch))).Error is null, "free one slot");
        await CheckSlotsAsync(31, 0);
        await RaceAsync(2, 1, 32, 0);
        await CleanupAsync();
    }

    private async Task SharedBudgetAsync()
    {
        var background = await RaceAsync(32, 16, 0, 16, "background");
        await RaceAsync(32, 16, 16, 16);
        Check((await Send(New("detach", background[0].Id))).Error is null, "detach writer");
        await directory.DisconnectAsync(client);
        await CheckSlotsAsync(16, 16);
        Check((await Send(New("list"))).Sessions is { Length: 32 } live && live.All(s => !s.Exited && !s.CanWrite),
            "detached and disconnected sessions must remain alive without writer");
        Check((await Send(Create())).Error == "session_limit", "disconnect must not release capacity");
        await CleanupAsync();
    }

    private async Task StartFailureAsync()
    {
        Check((await Send(Create("background") with { Text = "start-fails" })).Error == "shell_start_failed",
            "map provider failure");
        await CheckSlotsAsync(0, 0);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var starting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        provider.BeforeStart = token =>
        {
            starting.SetResult();
            return Task.Delay(Timeout.Infinite, token);
        };
        var pending = Send(Create("background"), cancel.Token);
        await starting.Task.WaitAsync(ct);
        await CheckSlotsAsync(0, 1);
        cancel.Cancel();
        try
        {
            await pending.WaitAsync(ct);
            throw new InvalidOperationException("Cancelled start returned a reply");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        Check(provider.Opened.Count == 0 && directory.Empty, "failed starts published a terminal");
        await CheckSlotsAsync(0, 0);
    }

    private async Task CollisionAsync()
    {
        var original = (await Send(Create())).Info!;
        var duplicate = await Send(Create("background"));
        Check(duplicate is { Error: "session_conflict", Info: null }, "reject duplicate session ID");
        Check(provider.Opened is [{ Disposals: 0 }, { Disposals: 1 }], "only conflicting terminal disposed");
        Check((await Send(New("list"))).Sessions!.Single() == original, "preserve original session and writer");
        await CheckSlotsAsync(1, 0);
        await CleanupAsync();
    }

    private async Task CancelledAfterStartAsync()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        provider.BeforeStart = _ =>
        {
            cancel.Cancel();
            return Task.CompletedTask; // Simulate a provider returning a terminal despite cancellation.
        };
        try
        {
            await Send(Create("background"), cancel.Token);
            throw new InvalidOperationException("Published despite cancellation before provider returned");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        Check(directory.Empty && provider.Opened.Single().Disposals == 1, "rollback cancelled terminal exactly once");
        await CheckSlotsAsync(0, 0);
    }

    private async Task FailedDisposalAsync()
    {
        var pending = new SessionDirectory.PendingSession(directory, "local");
        var terminal = new FakeTerminal(1) { DrainFailed = true };
        pending.Adopt(terminal);
        await CheckSlotsAsync(1, 0);
        try
        {
            await pending.DisposeAsync();
            throw new InvalidOperationException("Terminal disposal failure was lost");
        }
        catch (IOException failure) when (failure.Message == "injected_drain_failure") { }
        await CheckSlotsAsync(0, 0);
        await pending.DisposeAsync();
        Check(directory.Empty && terminal.Disposals == 1, "retry after failed rollback must be a no-op");
        await CheckSlotsAsync(0, 0);
    }

    private async Task CloseAndReapAsync()
    {
        var session = (await Send(Create())).Info!;
        var terminal = provider.Opened.Single();
        var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var draining = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        terminal.BeforeStopPrograms = () =>
        {
            stopping.SetResult();
            return stopped.Task.WaitAsync(ct);
        };
        terminal.FinishDisposal = () =>
        {
            draining.SetResult();
            return release.Task.WaitAsync(ct);
        };
        var close = Send(New("close", session.Id, session.Epoch));
        Task? shutdown = null;
        try
        {
            await stopping.Task.WaitAsync(ct);
            Check(!terminal.HasExited && !close.IsCompleted && terminal.Disposals == 0,
                "close must wait for programs to stop");
            stopped.SetResult();
            await draining.Task.WaitAsync(ct);
            Check((await close.WaitAsync(ct)).Error is null && terminal.HasExited, "close replies before terminal drain");
            Check((await Send(New("list"))).Sessions is [] &&
                  (await Send(New("close", session.Id, session.Epoch))).Error == "session_missing",
                "close removed the terminal and retry cannot dispose it twice");
            shutdown = directory.ReapAsync(all: true);
            // Nothing runs in the terminal any more, so its place is free while the console still closes.
            await CheckSlotsAsync(0, 0);
            Check(!shutdown.IsCompleted, "a shutdown must wait for a session that is ending already");
            Check((await Send(Create("background"))).Error == "session_conflict", "ID still draining");
            Check(provider.Opened.Last().Disposals == 1, "late collision must dispose the new process");
            await CheckSlotsAsync(0, 0);
        }
        finally
        {
            stopped.TrySetResult();
            release.TrySetResult();
        }
        await shutdown!.WaitAsync(ct);
        Check(terminal.Disposals == 1, "close and reaping must dispose once");
        var replacement = (await Send(Create("background"))).Info!;
        Check(replacement.Id == session.Id && replacement.ProcessId != session.ProcessId, "reuse ID after drain");
        await CheckSlotsAsync(0, 1);
        Check((await Send(New("list"))).Sessions!.Single() == replacement, "old close must not remove reused ID");
        provider.Opened.Last().DrainFailed = true;
        await directory.ReapAsync();
        Check(directory.Empty, "drain failure did not reap terminal");
        await CleanupAsync();
    }

    private async Task CloseWithFailedCleanupAsync()
    {
        var session = (await Send(Create())).Info!;
        var terminal = provider.Opened.Single();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failure = new IOException();
        int reports = 0;
        void Observe(string operation, Exception reported)
        {
            if (operation == "sessions.reap" && ReferenceEquals(reported, failure))
                Interlocked.Increment(ref reports);
        }
        terminal.IsIdle = true;
        terminal.FinishDisposal = async () =>
        {
            await release.Task.WaitAsync(ct);
            throw failure;
        };
        HostFailures.Reported += Observe;
        try
        {
            Check((await Send(New("close.idle", session.Id, session.Epoch)).WaitAsync(ct)).Error is null,
                "idle close acknowledges before a later disposal failure");
            var shutdown = directory.ReapAsync(all: true);
            Check(!shutdown.IsCompleted, "shutdown waits for failing cleanup");
            // The programs have stopped, so the answer to the close already frees the place.
            await CheckSlotsAsync(0, 0);
            release.SetResult();
            await shutdown.WaitAsync(ct);
            Check(directory.Events.Snapshot() is { Position: 2, Sessions: [] } && terminal.Disposals == 1 &&
                Volatile.Read(ref reports) == 1, "cleanup failure recorded once");
            await CheckSlotsAsync(0, 0);
        }
        finally
        {
            release.TrySetResult();
            HostFailures.Reported -= Observe;
        }
    }

    private async Task CloseWithFailedStopAsync(bool drainFailed)
    {
        var session = (await Send(Create())).Info!;
        var terminal = provider.Opened.Single();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        terminal.FinishDisposal = () => release.Task.WaitAsync(ct);
        terminal.BeforeStopPrograms = () =>
        {
            terminal.DrainFailed = drainFailed;
            return Task.FromException(new IOException());
        };
        try
        {
            var close = await Send(New("close", session.Id, session.Epoch)).WaitAsync(ct);
            var error = drainFailed ? SessionErrorCodes.SessionClosed : SessionErrorCodes.HostFailure;
            Check(close.Error == error && !directory.ActiveSessions.Any() && !directory.Empty,
                "a failed stop replies with an error before cleanup");
            await CheckSlotsAsync(1, 0);
        }
        finally { release.TrySetResult(); }
        await CleanupAsync();
    }

    private async Task CleanupAsync()
    {
        await directory.ReapAsync(all: true);
        Check(directory.Empty && provider.Opened.All(t => t.Disposals == 1), "dispose each terminal once");
        await CheckSlotsAsync(0, 0);
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
