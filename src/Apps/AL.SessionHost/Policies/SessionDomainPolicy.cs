using System.Globalization;
using AL.Runtime.Resources;
using AL.Session.Contracts;

namespace AL.SessionHost;

internal static class SessionDomainPolicy
{
    internal const string Local = "local", Background = "background";
    internal const int RootSlots = 8, BackgroundSlots = 4;

    // Reserve the entire policy ceiling until teardown. Live CPU throttling does not free capacity.
    internal static readonly ResourceBudget SessionCeiling = new(TerminalResourceSnapshot.CpuPolicyMaxBasisPoints,
        (long)TerminalResourceSnapshot.MemoryPolicyMaxBytes, TerminalResourceSnapshot.ProcessPolicyMax);

    internal static ResourceBudget ForSlots(int slots) => new(slots * SessionCeiling.HostCpuBasisPoints,
        slots * SessionCeiling.MemoryBytes, slots * SessionCeiling.ProcessSlots);

    internal static int Slots(ResourceBudget budget) => budget.ProcessSlots / SessionCeiling.ProcessSlots;

    internal static bool IsKnown(string? domain) => domain is Local or Background;

    internal static bool IsSlotLimit(string domain, string? value) => value is { Length: 1 } &&
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var slots) &&
        slots >= 1 && slots <= (domain == Background ? BackgroundSlots : RootSlots);

    internal static ResourceAdmission CreateAdmission() => new(ForSlots(RootSlots),
        new Dictionary<string, ResourceBudget> { [Local] = ForSlots(RootSlots), [Background] = ForSlots(BackgroundSlots) });
}
