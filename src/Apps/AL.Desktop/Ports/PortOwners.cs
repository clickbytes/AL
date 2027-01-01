namespace AL.Desktop;

/// <summary>A listener with the name of its process and the terminal that started it.</summary>
/// <param name="Terminal">The process ID of that terminal, or null for a process from elsewhere.</param>
internal sealed record PortOwner(LocalListener Listener, string Process, int? Terminal)
{
    /// <summary>Reads the tables of Windows, so it belongs in the background.</summary>
    /// <param name="terminals">The process IDs of the running terminals.</param>
    internal static PortOwner[] Read(HashSet<int> terminals)
    {
        var parents = ListenerProcesses.Parents();
        var listeners = LocalListeners.Read();
        var names = listeners.Select(row => row.Pid).Distinct().ToDictionary(pid => pid, ListenerProcesses.Name);
        return [.. listeners.Select(row => new PortOwner(row, names[row.Pid],
            ListenerProcesses.Owner(row.Pid, parents, terminals)))];
    }
}
