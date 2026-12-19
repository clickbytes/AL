using AL.Session.Contracts;

namespace AL.Desktop;

// Connection ownership changes only while the controller holds its operation gate.
internal sealed class SessionConnection
{
    internal Connection? Current { get; private set; }

    internal async Task<(string[] Shells, SessionInfo[] Inventory)> OpenAsync(CancellationToken token)
    {
        if (Current is not null) throw new InvalidOperationException("The session host is already connected.");
        var owner = await Connection.OpenAsync(token);
        try
        {
            string[] shells;
            try { shells = await owner.ShellsAsync(token); }
            catch (InvalidOperationException failure) when (failure.Message is "unknown_op" or "invalid_session")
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
