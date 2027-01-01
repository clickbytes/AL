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
}
