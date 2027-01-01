using AL.Session.Client;

internal static class OwnerConnectionChecks
{
    internal static async Task ElectionEndsEarlyAsync()
    {
        using var limit = new CancellationTokenSource(CheckLimits.Hang);
        var ct = limit.Token;

        foreach (bool successorElected in new[] { false, true })
        {
            int looked = 0, calls = 0, launches = 0;
            bool Present() => ++looked == 1 || successorElected;
            Task<int> Handshake(CancellationToken _)
            {
                if (++calls == 1) throw new EndOfStreamException();
                return Task.FromResult(2);
            }
            int generation = await OwnerConnection.OpenAsync(Present, () => launches++, Handshake, ct);
            Check(generation == 2 && looked == 2 && calls == 2 && launches == (successorElected ? 0 : 1));
        }
        Console.WriteLine("PASS EOF during election, successor already present or launched once");
    }

    internal static async Task RefusalsAsync()
    {
        using var limit = new CancellationTokenSource(CheckLimits.Hang);
        var ct = limit.Token;

        await Denied(new UnauthorizedAccessException("unknown_peer"), true, 1, ct);
        await Denied(new UnauthorizedAccessException("image_mismatch"), true, 1, ct);
        await Denied(new InvalidOperationException("invalid_version"), true, 1, ct);
        await Denied(new IOException(), true, 2, ct);
        await Denied(new IOException(), false, 1, ct);
        Console.WriteLine("PASS identity and protocol refusals final, existing owner IO retry bounded, no duplicate launch");
    }

    internal static async Task CancelledOpenAsync()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            await OwnerConnection.OpenAsync(() => throw new Exception(), () => throw new Exception(),
                _ => Task.FromResult(0), cancelled.Token);
            throw new Exception("cancelled open returned");
        }
        catch (OperationCanceledException) { }
        Console.WriteLine("PASS cancelled open never checks election or launches");
    }

    internal static async Task BusyWindowAsync()
    {
        using var limit = new CancellationTokenSource(CheckLimits.Hang);
        var ct = limit.Token;

        var window = new BusyWindow();
        SynchronizationContext.SetSynchronizationContext(window);
        var opening = OwnerConnection.OpenAsync(() => true, () => { }, async token =>
        {
            await Task.Delay(1, token);
            return 1;
        }, ct);
        SynchronizationContext.SetSynchronizationContext(null);
        Check(await opening.WaitAsync(ct) == 1 && window.Posts == 0);
        Console.WriteLine("PASS the handshake does not wait for a busy window");
    }

    private static async Task Denied(Exception reason, bool present, int expected, CancellationToken ct)
    {
        int attempts = 0, starts = 0;
        try
        {
            await OwnerConnection.OpenAsync<int>(() => present, () => starts++, _ =>
            {
                attempts++;
                throw reason;
            }, ct);
            throw new Exception("accepted");
        }
        catch (Exception ex) when (ReferenceEquals(ex, reason)) { }
        Check(attempts == expected && starts == (present ? 0 : 1));
    }

    private static void Check(bool success)
    {
        if (!success) throw new Exception("unexpected handshake state");
    }
}

// A window thread that never gets to the work it was handed.
file sealed class BusyWindow : SynchronizationContext
{
    private int posts;
    internal int Posts => Volatile.Read(ref posts);
    public override void Post(SendOrPostCallback d, object? state) => Interlocked.Increment(ref posts);
}
