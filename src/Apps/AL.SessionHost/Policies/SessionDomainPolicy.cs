using System.Globalization;
using AL.Resources;
using AL.Session.Contracts;

namespace AL.SessionHost;

internal static class SessionDomainPolicy
{
    internal const string Local = "local", Background = "background";
    internal const int RootSlots = 8, BackgroundSlots = 4;

    // Every terminal takes one slot and keeps one default CPU share reserved, even when a live cap is lowered.
    // Memory and process values are job caps, not memory set aside. A slot therefore allows the largest caps,
    // so that any mix of terminals is limited by the slot count alone.
    private static readonly TerminalJobLimits Largest = TerminalJobLimits.Agent;

    // Up to its starting cap a terminal holds only the default share. A higher cap is reserved in full.
    internal static ResourceBudget ReservationFor(TerminalJobLimits limits, int cpuBasisPoints = 0) => new(
        cpuBasisPoints > limits.CpuBasisPoints ? cpuBasisPoints : TerminalResourceSnapshot.DefaultCpuBasisPoints,
        (long)(limits.MemoryBytes ?? Largest.MemoryBytes!), limits.Processes ?? Largest.Processes!.Value);

    internal static ResourceBudget CeilingFor(TerminalJobLimits limits) => ReservationFor(limits) with
    { HostCpuBasisPoints = TerminalResourceSnapshot.CpuPolicyMaxBasisPoints };

    internal static ResourceBudget ForSlots(int slots) => new(slots * TerminalResourceSnapshot.DefaultCpuBasisPoints,
        slots * (long)Largest.MemoryBytes!, slots * Largest.Processes!.Value);

    // For ceilings only: reservations are counted, because a raised CPU cap does not take another slot.
    internal static int Slots(ResourceBudget ceiling) =>
        ceiling.HostCpuBasisPoints / TerminalResourceSnapshot.DefaultCpuBasisPoints;

    internal static bool IsKnown(string? domain) => domain is Local or Background;

    internal static bool IsSlotLimit(string domain, string? value) => value is { Length: 1 } &&
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var slots) &&
        slots >= 1 && slots <= (domain == Background ? BackgroundSlots : RootSlots);

    internal static ResourceAdmission CreateAdmission() => new(ForSlots(RootSlots),
        new Dictionary<string, ResourceBudget> { [Local] = ForSlots(RootSlots), [Background] = ForSlots(BackgroundSlots) });
}
