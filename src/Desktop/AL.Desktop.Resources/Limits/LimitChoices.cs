using System.Globalization;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>The three ways a person picks the limits of a terminal, in the order of the lists.</summary>
internal enum LimitChoice
{
    None,
    Economical,
    Custom
}

/// <summary>Which choice a value of limits is, and the words for it.</summary>
internal static class LimitChoices
{
    internal static IReadOnlyList<string> Labels { get; } =
        Array.AsReadOnly<string>(["No limit", "Economical", "Custom"]);

    /// <summary>A value follows from what is stored or in force, never from what was clicked last.</summary>
    internal static LimitChoice Of(TerminalJobLimits limits) =>
        limits == TerminalJobLimits.None ? LimitChoice.None
        : limits == TerminalJobLimits.Economical ? LimitChoice.Economical : LimitChoice.Custom;

    /// <summary>The limits in words, or "no limit".</summary>
    internal static string Describe(TerminalJobLimits limits)
    {
        var parts = new List<string>(3);
        if (limits.CpuBasisPoints is { } cpu) parts.Add($"{ResourceFormatting.Share(cpu)} of the processor");
        if (limits.MemoryBytes is { } memory) parts.Add($"{ResourceFormatting.Bytes(memory)} of memory");
        if (limits.Processes is { } count)
            parts.Add(count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " process" : " processes"));
        return parts.Count == 0 ? "no limit" : string.Join(", ", parts);
    }

    /// <summary>What a list says under a choice.</summary>
    internal static string Explain(LimitChoice choice) => choice switch
    {
        LimitChoice.None => "The terminal can use the whole computer.",
        LimitChoice.Economical => $"At most {Describe(TerminalJobLimits.Economical)}.",
        _ => "Leave a field empty for no limit."
    };
}
