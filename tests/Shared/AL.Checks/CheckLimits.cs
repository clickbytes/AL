using System.Globalization;

namespace AL.Checks;

/// <summary>
/// A limit guards a check against a hang. It does not measure speed, so an idle and a busy computer pass the same
/// checks. <c>AL_CHECK_TIME_FACTOR</c> stretches the limits for a computer that is slower still.
/// </summary>
public static class CheckLimits
{
    public const string FactorVariable = "AL_CHECK_TIME_FACTOR";

    /// <summary>The longest wait for one thing that only has to finish.</summary>
    public static TimeSpan Hang { get; } =
        TimeSpan.FromSeconds(60) * Factor(Environment.GetEnvironmentVariable(FactorVariable));

    /// <summary>The longest that a whole check may take before the run ends.</summary>
    public static TimeSpan Check => Hang * 3;

    public static double Factor(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 1;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var factor) &&
            factor is > 0 and <= 100) return factor;
        throw new FormatException($"{FactorVariable} must be a number above 0 and at most 100, not '{text}'.");
    }
}
