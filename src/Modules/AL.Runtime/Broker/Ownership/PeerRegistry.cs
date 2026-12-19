using AL.Runtime.Authorization;
using Modules;
using System.ComponentModel;
using System.Diagnostics;

namespace AL.Runtime.Broker;

// A retained handle disambiguates a process lifetime even after PID recycling.
// Permissions survive individual one-shot connections. Only a verified exit
// allows the corresponding policy entry (including a revocation) to be forgotten.
internal sealed class PeerRegistry(BrokerAuthorization policy) : IDisposable
{
    private readonly Dictionary<AuthenticatedPeer,Process> live = [];
    private readonly object gate = new();

    // Takes ownership of a process authenticated by Endpoint, even on failure.
    internal AuthenticatedPeer Enroll(Process process)
    {
        bool retained = false;
        try
        {
            var id = new AuthenticatedPeer(process.Id, process.StartTime.ToUniversalTime().Ticks);
            lock (gate)
            {
                if (process.HasExited) throw new ModuleError("unknown_peer");
                // Reconnects by another retained peer also drive cleanup.
                // Skip the scan when this is our only live registry entry.
                bool known = live.ContainsKey(id);
                if (!known || live.Count > 1) Reap();
                if (known) return id;
                policy.Bootstrap(id, BrokerPermission.Status | BrokerPermission.Measure);
                live.Add(id, process);
                retained = true;
                return id;
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            throw new ModuleError("unknown_peer");
        }
        finally
        {
            if (!retained) process.Dispose();
        }
    }

    private void Reap()
    {
        foreach (var (id, process) in live)
        {
            if (!process.HasExited) continue;
            policy.ForgetExited(id);
            live.Remove(id);
            process.Dispose();
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            foreach (var peer in live.Values) peer.Dispose();
            live.Clear();
        }
    }
}
