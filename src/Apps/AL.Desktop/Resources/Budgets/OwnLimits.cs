using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

/// <summary>What a terminal started with, as its host says it.</summary>
/// <param name="CpuCeiling">The most that the package of an extension allows. Null without such a cap.</param>
internal readonly record struct StartedLimits(LimitOrigin Origin, int? CpuCeiling = null)
{
    internal static StartedLimits Of(TerminalResourceSnapshot reading) =>
        new(reading.Origin, reading.Ceiling?.CpuBasisPoints);
}

/// <summary>
/// What a budget may do to the CPU limit of a terminal. An agent or extension terminal starts with a limit of its
/// own, which a budget replaces only with a value that somebody saved.
/// </summary>
internal static class OwnLimits
{
    /// <summary>Whether a budget leaves the terminal alone, because nothing sets a limit for it.</summary>
    internal static bool Keeps(LimitOrigin origin, int? planned) => planned is null && origin != LimitOrigin.None;

    /// <summary>Whether a budget leaves one terminal of a live session alone.</summary>
    internal static async Task<bool> KeepsAsync(BudgetTarget target, WorkspaceSessionLink terminal, int? planned) =>
        // Only a plan without a value can leave a terminal alone, so only then is the host asked.
        planned is null && Keeps((await BudgetReadings.ReadStartedAsync(target, [terminal], CancellationToken.None))
            .GetValueOrDefault(terminal).Origin, planned);

    /// <summary>The value to write where something sets one: never more than the package of an extension allows.</summary>
    internal static int? Write(StartedLimits started, int? planned) =>
        planned > started.CpuCeiling ? started.CpuCeiling : planned;

    /// <summary>The part of a plan that Apply writes, with the values that it writes.</summary>
    /// <param name="started">A terminal that is missing here could not be asked and counts as a shell.</param>
    internal static CpuAllocation[] Written(CpuAllocation[] plan,
        IReadOnlyDictionary<WorkspaceSessionLink, StartedLimits> started) =>
    [
        .. from allocation in plan
           let own = started.GetValueOrDefault(allocation.Terminal)
           where !Keeps(own.Origin, allocation.BasisPoints)
           select allocation with { BasisPoints = Write(own, allocation.BasisPoints) }
    ];

    /// <summary>Empty when no terminal is left alone.</summary>
    internal static string Kept(int count) => count switch
    {
        0 => "",
        1 => "1 terminal keeps its own limit",
        _ => $"{count} terminals keep their own limit"
    };
}
