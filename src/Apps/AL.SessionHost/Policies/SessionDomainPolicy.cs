using System.Globalization;
using AL.Resources;

namespace AL.SessionHost;

/// <summary>
/// How many terminals the host runs, in each domain and in all of them. The limits of their jobs are caps that reserve
/// nothing, so they do not count here.
/// </summary>
internal static class SessionDomainPolicy
{
    internal const string Local = "local", Background = "background";
    internal const int RootSlots = 32, BackgroundSlots = 16;

    internal static bool IsKnown(string? domain) => domain is Local or Background;

    internal static bool IsSlotLimit(string domain, int slots) =>
        slots >= 1 && slots <= (domain == Background ? BackgroundSlots : RootSlots);

    // The wire carries the number as text, written without a sign or leading zeros.
    internal static bool IsSlotLimit(string domain, string? value) => value is [not '0', ..] &&
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var slots) && IsSlotLimit(domain, slots);

    internal static ResourceAdmission CreateAdmission() => new(RootSlots,
        new Dictionary<string, int> { [Local] = RootSlots, [Background] = BackgroundSlots });
}
