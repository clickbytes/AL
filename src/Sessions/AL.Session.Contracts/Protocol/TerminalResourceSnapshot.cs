namespace AL.Session.Contracts;

public enum ResourceReadingState { Unknown, Known, Unconfigured, Unsupported }

public readonly record struct ResourceReading<T>(ResourceReadingState State, T? Value) where T : struct
{
    public static ResourceReading<T> Unsupported => new(ResourceReadingState.Unsupported, null);
    public static ResourceReading<T> Known(T value) => new(ResourceReadingState.Known, value);
}

public sealed record TerminalResourceSnapshot(
    ResourceReading<int> RequestedCpuBasisPoints,
    ResourceReading<ulong> RequestedMemoryBytes,
    ResourceReading<int> RequestedProcesses,
    ResourceReading<int> LocalCpuBasisPoints,
    ResourceReading<ulong> LocalMemoryBytes,
    ResourceReading<int> LocalProcesses,
    ResourceReading<int> AncestorCpuBasisPoints,
    ResourceReading<ulong> AncestorMemoryBytes,
    ResourceReading<int> AncestorProcesses,
    ResourceReading<long> TotalCpuTime100ns,
    ResourceReading<ulong> PeakJobMemoryBytes,
    ResourceReading<int> ActiveProcesses)
{
    // Current memory charged to the Windows job. Its commit is distinct from resident RAM.
    public ResourceReading<ulong> CurrentJobCommitBytes { get; init; }

    /// <summary>What the host last asked Windows for. Change one value of it to keep the others.</summary>
    public TerminalJobLimits RequestedLimits =>
        new(RequestedCpuBasisPoints.Value, RequestedMemoryBytes.Value, RequestedProcesses.Value);

    public const int DefaultCpuBasisPoints = 500;
    public const int CpuPolicyMaxBasisPoints = 4000;
    public const ulong MemoryPolicyMaxBytes = 1UL << 30;
    // Interactive shells must accommodate launchers, their CLI and helper processes.
    public const int ProcessPolicyMax = 16;

    public static TerminalResourceSnapshot Unsupported { get; } = new(
        ResourceReading<int>.Unsupported, ResourceReading<ulong>.Unsupported, ResourceReading<int>.Unsupported,
        ResourceReading<int>.Unsupported, ResourceReading<ulong>.Unsupported, ResourceReading<int>.Unsupported,
        ResourceReading<int>.Unsupported, ResourceReading<ulong>.Unsupported, ResourceReading<int>.Unsupported,
        ResourceReading<long>.Unsupported, ResourceReading<ulong>.Unsupported, ResourceReading<int>.Unsupported);
}
