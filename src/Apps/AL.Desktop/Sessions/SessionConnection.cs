using AL.Session.Contracts;

namespace AL.Desktop;

// Connection ownership changes only while the controller holds its operation gate.
internal sealed class SessionConnection(Func<CancellationToken, Task<Connection>> open)
{
    internal Connection? Current { get; private set; }

    internal async Task<(string[] Shells, SessionInfo[] Inventory)> OpenAsync(CancellationToken token)
    {
        if (Current is not null) throw new InvalidOperationException("The session host is already connected.");
        var owner = await open(token);
        try
        {
            string[] shells;
            try { shells = await owner.ShellsAsync(token); }
            catch (InvalidOperationException failure) when (failure.Message is SessionErrorCodes.UnknownOp or SessionErrorCodes.InvalidSession)
            {
                // Earlier v1 owners advertised no shell inventory.
                shells = ["powershell", "cmd"];
            }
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
