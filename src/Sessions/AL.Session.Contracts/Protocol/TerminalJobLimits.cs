namespace AL.Session.Contracts;

/// <summary>Job limits of one terminal. The host admits it with the same values that the job enforces.</summary>
public sealed record TerminalJobLimits(int CpuBasisPoints, ulong MemoryBytes, int Processes)
{
    public static TerminalJobLimits Shell { get; } = new(TerminalResourceSnapshot.DefaultCpuBasisPoints,
        TerminalResourceSnapshot.MemoryPolicyMaxBytes, TerminalResourceSnapshot.ProcessPolicyMax);

    /// <summary>
    /// Terminals started with an agent profile. Sized for a .NET build with a Native AOT publish inside the job,
    /// next to build servers that stay running.
    /// </summary>
    public static TerminalJobLimits Agent { get; } = new(TerminalResourceSnapshot.CpuPolicyMaxBasisPoints, 8UL << 30, 64);
}

/// <summary>What the host decided about one process besides its command line.</summary>
public sealed record TerminalLaunchContext(IReadOnlyDictionary<string, string> Environment, TerminalJobLimits Limits)
{
    // The environment can hold credentials of other tools, so it never appears in text.
    public override string ToString() => nameof(TerminalLaunchContext);
}
