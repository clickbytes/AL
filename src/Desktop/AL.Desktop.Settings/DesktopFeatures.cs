using System.Text.Json.Serialization;

namespace AL.Desktop;

/// <summary>Stable names of the optional tools. Files includes Quick Look.</summary>
[Flags]
[JsonConverter(typeof(JsonStringEnumConverter<DesktopFeature>))]
internal enum DesktopFeature
{
    Files = 1,
    TaskReview = 2,
    Stt = 4,
    AskAl = 8,
    Ports = 16,
    Recipes = 32,
    OutputComparison = 64
}

/// <summary>Only explicit opt-outs are stored. Availability alone never starts a tool or grants consent.</summary>
internal readonly record struct DesktopFeatures(DesktopFeature Disabled)
{
    private const DesktopFeature All = DesktopFeature.Files | DesktopFeature.TaskReview | DesktopFeature.Stt |
        DesktopFeature.AskAl | DesktopFeature.Ports | DesktopFeature.Recipes | DesktopFeature.OutputComparison;

    internal bool IsValid => (Disabled & ~All) == 0;
    internal bool IsEnabled(DesktopFeature feature) => (Disabled & feature) == 0;

    internal DesktopFeatures With(DesktopFeature feature, bool enabled)
    {
        if (!Enum.IsDefined(feature)) throw new ArgumentOutOfRangeException(nameof(feature));
        return new(enabled ? Disabled & ~feature : Disabled | feature);
    }
}
