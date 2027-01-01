using AL.Session.Contracts;

namespace AL.Desktop;

// Connection ownership changes only while the controller holds its operation gate.
internal sealed class SessionConnection(Func<CancellationToken, Task<Connection>> open)
{
    internal Connection? Current { get; private set; }
    /// <summary>The connection for a call that cannot do without one.</summary>
    internal Connection Owner => Current ?? throw new InvalidOperationException("The session host is unavailable.");
    internal Guid Generation => Current?.Generation ?? default;

    internal async Task<(string[] Shells, SessionInfo[] Inventory)> OpenAsync(CancellationToken token)
    {
        if (Current is not null) throw new InvalidOperationException("The session host is already connected.");
        var owner = await open(token);
        try
        {
            var shells = await owner.ShellsAsync(token);
            var inventory = await owner.ListAsync(token);
            token.ThrowIfCancellationRequested();
            Current = owner;
            return (shells, inventory);
        }
        catch
        {
            await owner.DisposeAsync();
            throw;
        }
    }

    internal Connection? Disconnect()
    {
        var owner = Current;
        Current = null;
        return owner;
    }
}
