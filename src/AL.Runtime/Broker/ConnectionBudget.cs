namespace AL.Runtime.Broker;

// Single owner. A completed task keeps its place until the driver observes
// its result. The driver also owns the one pending accept on this lane.
internal sealed class ConnectionBudget(int capacity)
{
    internal const int Measurements = 16;
    internal const int Status = 4;
    internal const int ServiceMilliseconds = 4000;

    private readonly List<Task> clients = new(capacity);
    internal bool IsIdle => clients.Count == 0;
    internal bool Available => clients.Count < capacity;

    internal void Track(Task service)
    {
        if (!Available) throw new InvalidOperationException("Connection budget exhausted");
        clients.Add(service);
    }

    internal async Task CollectAsync()
    {
        for (int i = clients.Count - 1; i >= 0; i--)
        {
            if (!clients[i].IsCompleted) continue;
            await clients[i];
            clients.RemoveAt(i);
        }
    }

    internal void Watch(List<Task> changes) => changes.AddRange(clients);
    internal Task DrainAsync() => Task.WhenAll(clients);
}
