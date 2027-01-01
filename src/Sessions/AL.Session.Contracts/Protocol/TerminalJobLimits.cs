namespace AL.Session.Contracts;

/// <summary>Limits that the job of one terminal enforces. A missing value means no limit.</summary>
public sealed record TerminalJobLimits(int? CpuBasisPoints, ulong? MemoryBytes, int? Processes)
{
    /// <summary>Less memory than this ends a shell before it shows a prompt.</summary>
    public const ulong MinMemoryBytes = 64UL << 20;

    public static TerminalJobLimits None { get; } = new(null, null, null);

    /// <summary>For a program that should stay in the background of the user's own work.</summary>
    public static TerminalJobLimits Economical { get; } = new(TerminalResourceSnapshot.DefaultCpuBasisPoints,
        TerminalResourceSnapshot.MemoryPolicyMaxBytes, TerminalResourceSnapshot.ProcessPolicyMax);

    public static TerminalJobLimits Shell => Economical;

    /// <summary>
    /// Terminals started with an agent profile. Sized for a .NET build with a Native AOT publish inside the job,
    /// next to build servers that stay running.
    /// </summary>
    public static TerminalJobLimits Agent { get; } = new(TerminalResourceSnapshot.CpuPolicyMaxBasisPoints, 8UL << 30, 64);

    public bool IsValid() => CpuBasisPoints is null or >= 1 and <= TerminalResourceSnapshot.CpuPolicyMaxBasisPoints &&
        MemoryBytes is null or >= MinMemoryBytes && Processes is null or >= 1;
}

/// <summary>What the host decided about one process besides its command line.</summary>
public sealed record TerminalLaunchContext(IReadOnlyDictionary<string, string> Environment, TerminalJobLimits Limits)
{
    // The environment can hold credentials of other tools, so it never appears in text.
    public override string ToString() => nameof(TerminalLaunchContext);
}
