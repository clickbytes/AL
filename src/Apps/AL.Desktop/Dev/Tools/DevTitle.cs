namespace AL.Desktop;

internal static class DevTitle
{
    internal const string Marker = " · DEV";

    // Adds or removes the marker without touching the rest of the title.
    internal static string Compose(string? title, bool enabled)
    {
        var plain = title ?? "";
        if (plain.EndsWith(Marker, StringComparison.Ordinal)) plain = plain[..^Marker.Length];
        return enabled ? plain + Marker : plain;
    }
}
