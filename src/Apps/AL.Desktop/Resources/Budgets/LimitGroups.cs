using System.Globalization;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>The words for the host's admission domains, which a person knows as limit groups.</summary>
internal static class LimitGroups
{
    private const string Standard = "local";
    private const string Small = "background";

    internal static string Label(string? id) => id switch
    {
        null or Standard => "Standard (up to 8 terminals)",
        Small => "Small (up to 4 terminals)",
        _ => id
    };

    /// <summary>
    /// Both the unchosen group and the standard one are "Standard". The list offers the one that is stored.
    /// </summary>
    internal static bool Offers(string? id, string? stored) => id != (stored == Standard ? null : Standard);

    /// <summary>What a processor limit leaves room for in a group.</summary>
    internal static string Explain(int cpuBasisPoints, string? id)
    {
        const int reservedAtLeast = 500, reservedInTotal = TerminalResourceSnapshot.CpuPolicyMaxBasisPoints;
        var terminals = Math.Min(id == Small ? 4 : 8, reservedInTotal / Math.Max(cpuBasisPoints, reservedAtLeast));
        var percent = (cpuBasisPoints / 100m).ToString("0.##", CultureInfo.CurrentCulture);
        return "AL reserves at least 5 % for every terminal and can reserve 40 % in total. " +
            $"At {percent} % there is room for {terminals} {(terminals == 1 ? "terminal" : "terminals")}. " +
            "Agent terminals keep their own limit of 40 %.";
    }
}
