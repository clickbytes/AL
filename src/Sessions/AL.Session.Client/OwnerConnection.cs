namespace AL.Session.Client;

// Only hello/bind may run here. Never retry a session command.
internal static class OwnerConnection
{
    // The host waits a few seconds for each step of the handshake. A window that is still drawing would take longer
    // to continue on its own thread, so nothing here runs there.
    internal static Task<T> OpenAsync<T>(Func<bool> present, Action launch,
        Func<CancellationToken, Task<T>> handshake, CancellationToken ct) =>
        Task.Run(() => ConnectAsync(present, launch, handshake, ct), ct);

    private static async Task<T> ConnectAsync<T>(Func<bool> present, Action launch,
        Func<CancellationToken, Task<T>> handshake, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        bool started = false, retriedIo = false;
        while (true)
        {
            limit.Token.ThrowIfCancellationRequested();
            if (!present() && !started)
            {
                launch();
                started = true;
            }
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
            attempt.CancelAfter(TimeSpan.FromSeconds(started ? 9 : 2));
            try { return await handshake(attempt.Token); }
            catch (Exception ex) when (Cause(ex) is IOException or OperationCanceledException or TimeoutException)
            {
                if (limit.IsCancellationRequested || started) throw;
                // EOF can precede release of the election mutex. Its name alone cannot
                // tell the expiring process from a replacement. Recheck after a pause.
                if (Cause(ex) is IOException)
                {
                    if (retriedIo) throw;
                    retriedIo = true;
                }
                await Task.Delay(50, limit.Token);
            }
        }
    }

    // The retry rules depend on what broke the exchange, not on the channel's wrapper.
    private static Exception Cause(Exception failure) =>
        failure is SessionConnectionException { InnerException: { } cause } ? cause : failure;
}
