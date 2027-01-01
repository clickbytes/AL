namespace AL.Desktop;

/// <summary>The words for the host's admission domains, which a person knows as limit groups.</summary>
internal static class LimitGroups
{
    private const string Standard = "local";
    private const string Small = "background";

    internal static string Label(string? id) => id switch
    {
        null or Standard => "Standard (up to 32 terminals)",
        Small => "Small (up to 16 terminals)",
        _ => id
    };

    /// <summary>The most terminals that the host lets a group take; for the standard group, that it runs at all.</summary>
    internal static int MostTerminals(string? id) => id == Small ? 16 : 32;

    /// <summary>
    /// Both the unchosen group and the standard one are "Standard". The list offers the one that is stored.
    /// </summary>
    internal static bool Offers(string? id, string? stored) => id != (stored == Standard ? null : Standard);
}
