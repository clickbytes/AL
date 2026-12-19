using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed class Connection(SessionClient client) : IAsyncDisposable
{
    internal static async Task<Connection> OpenAsync(CancellationToken ct) =>
        new(await SessionClient.OpenAsync(ct));

    internal int OwnerProcessId => client.OwnerProcessId;
    internal long OwnerStartedUtcTicks => client.OwnerStartedUtcTicks;
    internal Guid Generation => client.Generation;
    internal Task<string[]> ShellsAsync(CancellationToken ct) => client.ShellsAsync(ct);
    internal Task<SessionInfo[]> ListAsync(CancellationToken ct) => client.ListAsync(ct);
    internal Task<SessionInfo> CreateAsync(string shell, int columns, int rows, CancellationToken ct) =>
        client.CreateAsync(shell, columns, rows, ct);
    internal Task<SessionInfo> AttachAsync(Guid id, CancellationToken ct) => client.AttachAsync(id, ct);
    internal Task<SessionInfo> TakeAsync(Guid id, long epoch, CancellationToken ct) => client.TakeAsync(id, epoch, ct);
    private bool polling;

    internal async Task<View> ReadAsync(Guid id, long after, CancellationToken ct)
    {
        if (!polling)
        {
            try { return await client.FollowAsync(id, after, ct); }
            catch (InvalidOperationException failure) when (failure.Message is "unknown_op" or "wrong_channel")
            {
                polling = true;
            }
        }
        // Earlier v1 owners only expose 'read'. Never retry a mutation here.
        if (after >= 0) await Task.Delay(30, ct);
        return await client.ReadAsync(id, after, ct);
    }
    internal Task WriteAsync(Guid id, long epoch, string text, CancellationToken ct) =>
        client.WriteAsync(id, epoch, text, ct);
    internal Task ResizeAsync(Guid id, long epoch, int columns, int rows, CancellationToken ct) =>
        client.ResizeAsync(id, epoch, columns, rows, ct);
    internal Task DetachAsync(Guid id, CancellationToken ct) => client.DetachAsync(id, ct);
    internal Task CloseAsync(Guid id, long epoch, CancellationToken ct) => client.CloseAsync(id, epoch, ct);
    public ValueTask DisposeAsync() => client.DisposeAsync();
}
