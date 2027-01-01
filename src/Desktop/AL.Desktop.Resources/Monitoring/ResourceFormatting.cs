using System.Globalization;
using AL.Session.Contracts;

namespace AL.Desktop;

// Keep native measurement units and missing-value states at the contract boundary.
internal static class ResourceFormatting
{
    private static readonly string[] Units = ["B", "KiB", "MiB", "GiB", "TiB", "PiB", "EiB"];

    internal static string Percent(int basisPoints) =>
        (basisPoints / 100m).ToString("0.##", CultureInfo.InvariantCulture) + "%";

    /// <summary>A CPU limit that a person set or a budget planned.</summary>
    internal static string CpuCap(int? basisPoints) => basisPoints is { } value ? Percent(value) : "No limit";

    /// <summary>A share of the processor as a sentence or a table row writes it.</summary>
    internal static string Share(double basisPoints) =>
        (basisPoints / 100).ToString("0.##", CultureInfo.InvariantCulture) + " %";

    internal static string Bytes(ulong bytes) => Memory(ResourceReading<ulong>.Known(bytes));

    internal static string Cpu(ResourceReading<int>? reading) => Format(reading, Percent);

    internal static string Count(ResourceReading<int>? reading) =>
        Format(reading, value => value.ToString(CultureInfo.InvariantCulture));

    internal static string Memory(ResourceReading<ulong>? reading) => Format(reading, bytes =>
    {
        var amount = (decimal)bytes;
        var index = 0;
        while (amount >= 1024 && index < Units.Length - 1)
        {
            amount /= 1024;
            index++;
        }
        return amount.ToString("0.#", CultureInfo.InvariantCulture) + " " + Units[index];
    });

    internal static string Duration(ResourceReading<long>? reading) => Format(reading, ticks =>
    {
        if (ticks == 0) return "0 ms";
        if (ticks < TimeSpan.TicksPerMillisecond) return "<1 ms";
        if (ticks < TimeSpan.TicksPerSecond)
            return (ticks / (decimal)TimeSpan.TicksPerMillisecond).ToString("0", CultureInfo.InvariantCulture) + " ms";
        if (ticks < TimeSpan.TicksPerMinute)
            return (ticks / (decimal)TimeSpan.TicksPerSecond).ToString("0.##", CultureInfo.InvariantCulture) + " s";
        var duration = TimeSpan.FromTicks(ticks);
        return FormattableString.Invariant($"{ticks / TimeSpan.TicksPerMinute} min {duration.Seconds} s");
    });

    private static string Format<T>(ResourceReading<T>? reading, Func<T, string> render) where T : struct =>
        reading switch
        {
            { State: ResourceReadingState.Known, Value: { } value } => render(value),
            { State: ResourceReadingState.Unsupported } => "Unsupported",
            { State: ResourceReadingState.Unconfigured } => "No limit",
            _ => "Unavailable"
        };
}
