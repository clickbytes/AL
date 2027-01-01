using System.Globalization;

namespace AL.Desktop;

/// <summary>The CPU limit of a new terminal as the person types it: percent of the host, stored in basis points.</summary>
internal static class CpuLimitText
{
    private const decimal BasisPointsPerPercent = 100m;
    private const decimal Minimum = 1 / BasisPointsPerPercent;
    private const decimal Maximum =
        AL.Session.Contracts.TerminalResourceSnapshot.CpuPolicyMaxBasisPoints / BasisPointsPerPercent;

    internal const string Refusal = "Enter a number from 0.01 to 40.";

    internal static string Format(int basisPoints) =>
        (basisPoints / BasisPointsPerPercent).ToString("0.00", CultureInfo.CurrentCulture);

    internal static bool TryRead(string text, out int basisPoints)
    {
        basisPoints = 0;
        // Both decimal separators, without group separators: "1,5" is never fifteen.
        if (!decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var percent) || percent < Minimum || percent > Maximum)
            return false;
        basisPoints = decimal.ToInt32(decimal.Round(percent * BasisPointsPerPercent));
        return true;
    }
}
