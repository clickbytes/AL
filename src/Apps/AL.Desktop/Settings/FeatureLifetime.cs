namespace AL.Desktop;

/// <summary>One per window. A pending action belongs to the uninterrupted period for which its tool was enabled.</summary>
internal sealed class FeatureLifetime
{
    private readonly Dictionary<DesktopFeature, Access> active = [];
    private DesktopFeatures current;

    internal void Apply(DesktopFeatures features)
    {
        if (features == current) return;
        current = features;
        foreach (var feature in Enum.GetValues<DesktopFeature>())
            if (!features.IsEnabled(feature) && active.Remove(feature, out var access))
                access.Valid = false;
    }

    internal Func<bool> Capture(DesktopFeature feature)
    {
        if (!current.IsEnabled(feature)) return static () => false;
        if (!active.TryGetValue(feature, out var access)) active.Add(feature, access = new());
        return access.Check;
    }

    // An old command must not keep the window alive or become valid after a second toggle.
    private sealed class Access
    {
        internal bool Valid = true;
        internal bool Check() => Valid;
    }
}
