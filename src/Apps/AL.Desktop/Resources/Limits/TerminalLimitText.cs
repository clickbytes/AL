using System.Globalization;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>The custom limits as a person types them. An empty field is no limit.</summary>
internal static class TerminalLimitText
{
    private const decimal BytesPerGibibyte = 1UL << 30;
    // Windows counts the memory of a job in pages, so a value between two of them would not read back as typed.
    private const decimal PageBytes = 4096;
    private const decimal MinimumGibibytes = TerminalJobLimits.MinMemoryBytes / BytesPerGibibyte;
    private const decimal MaximumGibibytes = 1024;
    private const int MaximumProcesses = 10_000;

    internal const string CpuRefusal = "Enter a number from 0.01 to 40, or leave it empty.";
    internal const string MemoryRefusal = "Enter a number from 0.0625 to 1024, or leave it empty.";
    internal const string ProcessRefusal = "Enter a whole number from 1 to 10000, or leave it empty.";

    internal static string FormatCpu(int? basisPoints) =>
        basisPoints is { } value ? CpuLimitText.Format(value) : "";

    internal static string FormatMemory(ulong? bytes) =>
        bytes is { } value ? (value / BytesPerGibibyte).ToString("0.####", CultureInfo.CurrentCulture) : "";

    internal static string FormatProcesses(int? processes) => processes?.ToString(CultureInfo.CurrentCulture) ?? "";

    internal static bool TryReadCpu(string text, out int? basisPoints)
    {
        basisPoints = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!CpuLimitText.TryRead(text, out var value)) return false;
        basisPoints = value;
        return true;
    }

    internal static bool TryReadMemory(string text, out ulong? bytes)
    {
        bytes = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        // Both decimal separators, without group separators: "1,5" is never fifteen.
        if (!decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var gibibytes) ||
            gibibytes < MinimumGibibytes || gibibytes > MaximumGibibytes)
            return false;
        bytes = (ulong)(decimal.Round(gibibytes * BytesPerGibibyte / PageBytes) * PageBytes);
        return true;
    }

    internal static bool TryReadProcesses(string text, out int? processes)
    {
        processes = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ||
            value is < 1 or > MaximumProcesses)
            return false;
        processes = value;
        return true;
    }
}
