using System.Diagnostics;
using System.Globalization;
using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.SessionProbe;

internal static class OwnershipChecks
{
    private const int Rounds = 8;
    private const string ForbiddenInput = "set /a ALT9COUNT+=100 >nul\r";

    internal static async Task RunAsync(CancellationToken ct)
    {
        await using var first = await SessionClient.OpenAsync(ct);
        await using var second = await SessionClient.OpenAsync(ct);
        await using var third = await SessionClient.OpenAsync(ct);
        SessionClient[] clients = [first, second, third];
        Require(clients.All(client => client.Generation == first.Generation &&
            client.OwnerProcessId == first.OwnerProcessId &&
            client.OwnerStartedUtcTicks == first.OwnerStartedUtcTicks), "shared live owner");
        var session = await first.CreateAsync("cmd", 90, 24, ct);
        Require(session is { CanWrite: true, Exited: false }, "creator controls cmd");
        Guid id = session.Id;
        using var shell = Process.GetProcessById(session.ProcessId);
        _ = shell.Handle;
        Require(shell.StartTime.ToUniversalTime().Ticks == session.StartedUtcTicks, "stable child identity");

        await AttachObserverAsync(second, id, session.Epoch, ct);
        await AttachObserverAsync(third, id, session.Epoch, ct);
        await first.WriteAsync(id, session.Epoch, "set ALT9COUNT=0\r", ct);
        await RequireRevokedAsync(second, id, session.Epoch, "observer", ct);
        await first.DetachAsync(id, ct);
        await RejectAsync(() => first.ReadAsync(id, -1, ct), "not_attached");
        await RejectAsync(() => first.WriteAsync(id, session.Epoch, ForbiddenInput, ct), "not_attached");
        long epoch = checked(session.Epoch + 1);
        await AttachObserverAsync(first, id, epoch, ct);

        SessionClient winner = first;
        for (int round = 1; round <= Rounds; round++)
        {
            var previous = winner;
            var observers = clients.Where(client => client != previous).ToArray();
            await AttachObserverAsync(observers[0], id, epoch, ct);
            await AttachObserverAsync(observers[1], id, epoch, ct);
            var (owner, loser, grant) = await RaceAsync(observers[0], observers[1], id, epoch, ct);
            Require(grant.CanWrite && grant.Epoch == epoch + 1 && grant.ProcessId == session.ProcessId &&
                grant.StartedUtcTicks == session.StartedUtcTicks && !grant.Exited, "single epoch advance and same child");
            await RequireRevokedAsync(loser, id, epoch, "stale_epoch", ct);
            await RequireRevokedAsync(previous, id, epoch, "stale_epoch", ct);
            winner = owner;
            epoch = grant.Epoch;

            var roundText = round.ToString(CultureInfo.InvariantCulture);
            await winner.WriteAsync(id, epoch, "set /a ALT9COUNT+=1 >nul\r", ct);
            await winner.WriteAsync(id, epoch, $"echo AL-T9-COUNT-{roundText}:%ALT9COUNT%\r", ct);
            var observed = await WaitForMarkerAsync(loser, id, $"AL-T9-COUNT-{roundText}:", ct);
            Require(observed.Marker == $"AL-T9-COUNT-{roundText}:{roundText}", "exact cumulative command count");
            Require(observed.Frame is { Columns: 90, Rows: 24 }, "rejected resize had no effect");
        }

        long offset = (await winner.ReadAsync(id, -1, ct)).Frame!.Offset;
        await winner.ResizeAsync(id, epoch, 100, 30, ct);
        var resized = await winner.ReadAsync(id, offset, ct);
        Require(resized.Frame is { Columns: 100, Rows: 30 } && resized.Frame.Offset > offset, "authorized resize");
        await winner.CloseAsync(id, epoch, ct);
        using var exitLimit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        exitLimit.CancelAfter(TimeSpan.FromSeconds(5));
        await shell.WaitForExitAsync(exitLimit.Token);
        Require(!(await first.ListAsync(ct)).Any(info => info.Id == id), "closed session removed");

        Console.WriteLine(FormattableString.Invariant(
            $$"""{"clients":3,"races":{{Rounds}},"winners":{{Rounds}},"staleTakeDenials":{{Rounds}},"staleMutationDenials":{{Rounds * 6}},"observerMutationDenials":3,"detachedDenials":2,"counter":{{Rounds}},"authorizedResize":1,"confirmedChildExit":1}"""));
    }

    private static async Task AttachObserverAsync(SessionClient client, Guid id, long epoch, CancellationToken ct)
    {
        var info = await client.AttachAsync(id, ct);
        Require(!info.CanWrite && info.Epoch == epoch && !info.Exited, "attached observer");
    }

    private static async Task<(SessionClient Owner, SessionClient Loser, SessionInfo Grant)> RaceAsync(
        SessionClient left, SessionClient right, Guid id, long epoch, CancellationToken ct)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<SessionInfo?> TakeAsync(SessionClient client)
        {
            await gate.Task.WaitAsync(ct);
            try { return await client.TakeAsync(id, epoch, ct); }
            catch (InvalidOperationException failure) when (failure.Message == "stale_epoch") { return null; }
        }

        var attemptLeft = TakeAsync(left);
        var attemptRight = TakeAsync(right);
        gate.SetResult();
        var outcomes = await Task.WhenAll(attemptLeft, attemptRight);
        Require((outcomes[0] is null) != (outcomes[1] is null), "one takeover and one stale contender");
        return outcomes[0] is { } grant ? (left, right, grant) : (right, left, outcomes[1]!);
    }

    private static async Task RequireRevokedAsync(
        SessionClient client, Guid id, long epoch, string error, CancellationToken ct)
    {
        await RejectAsync(() => client.WriteAsync(id, epoch, ForbiddenInput, ct), error);
        await RejectAsync(() => client.ResizeAsync(id, epoch, 101, 31, ct), error);
        await RejectAsync(() => client.CloseAsync(id, epoch, ct), error);
    }

    private static async Task RejectAsync(Func<Task> action, string error)
    {
        try { await action(); }
        catch (InvalidOperationException failure) when (failure.Message == error) { return; }
        throw new InvalidOperationException($"t9_expected_{error}");
    }

    internal static async Task<(TerminalFrame Frame, string Marker)> WaitForMarkerAsync(
        SessionClient client, Guid id, string prefix, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        long offset = -1;
        while (true)
        {
            var view = await client.ReadAsync(id, offset, deadline.Token);
            if (view.Frame is { } frame)
            {
                var marker = frame.Runs.GroupBy(run => run.Row)
                    .Select(row => string.Concat(row.OrderBy(run => run.Column).Select(run => run.Text)).Trim())
                    .LastOrDefault(line => line.StartsWith(prefix, StringComparison.Ordinal));
                if (marker is not null)
                    return (frame, marker);
                offset = frame.Offset;
            }
            await Task.Delay(20, deadline.Token);
        }
    }

    private static void Require(bool condition, string scenario)
    {
        if (!condition)
            throw new InvalidOperationException($"t9_{scenario.Replace(' ', '_')}");
    }
}
