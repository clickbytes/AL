namespace AL.PtyProbe;

internal sealed record ProcessIdentity(uint Pid, string CreatedFileTime)
{
    internal static ProcessIdentity Of(ProcessLease lease) => new(lease.Pid, lease.CreatedFileTime.ToString());
    internal long Created() => long.Parse(CreatedFileTime);
}

internal sealed record OwnerHandshake(ProcessIdentity Owner, ProcessIdentity Root, ProcessIdentity Child,
    JobSettings Settings, long InitialCounter, long NextCounter)
{
    // Sent over the owner's private stdout pipe. No job handle crosses this boundary.
    internal static void Signal(Capture output, JobSettings settings, ProcessLease root, ProcessLease child)
    {
        using var owner = ProcessLease.Observe((uint)Environment.ProcessId);
        long first = CpuMeasurement.LastCounter(output);
        if (!SpinWait.SpinUntil(() => CpuMeasurement.LastCounter(output) > first, 4000))
            throw new TimeoutException("Work did not advance");
        var message = new OwnerHandshake(ProcessIdentity.Of(owner), ProcessIdentity.Of(root),
            ProcessIdentity.Of(child), settings, first, CpuMeasurement.LastCounter(output));
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(message));
        // EOF, an explicit cancellation or timeout returns to normal owner cleanup.
        _ = Console.In.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
    }
}
