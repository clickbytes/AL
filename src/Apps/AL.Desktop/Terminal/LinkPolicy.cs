using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AL.Desktop;

/// <param name="Target">What is shown to the user and what is opened: the same text.</param>
/// <param name="Confirm">The screen shows another address than the one that would open.</param>
internal sealed record LinkDecision(string Target, bool Confirm);

/// <summary>Which addresses may be opened: absolute http and https without anything that hides the host.</summary>
internal static partial class LinkPolicy
{
    internal const int AddressLimit = 2048;

    /// <param name="visibleText">The text of a link that the program named itself, or null.</param>
    /// <returns>Null when the address must not be opened.</returns>
    internal static LinkDecision? Check(string address, string? visibleText = null)
    {
        if (Parse(address) is not { } link) return null;
        return new(link.Target, visibleText is not null && NamesAnotherHost(visibleText, link.Host));
    }

    private static (string Target, string Host)? Parse(string address)
    {
        if (address.Length is 0 or > AddressLimit || !Visible(address) || address.Contains('\\')) return null;
        var start = address.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? 8 :
            address.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? 7 : 0;
        if (start == 0) return null;
        var end = address.IndexOfAny(['/', '?', '#'], start);
        if (end < 0) end = address.Length;
        var authority = address.AsSpan(start, end - start);
        // User info and escapes make the host that opens differ from the one that is read.
        if (authority.IsEmpty || authority.Contains('@') || authority.Contains('%')) return null;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length != 0)
            return null;
        string host;
        try { host = uri.HostNameType == UriHostNameType.IPv6 ? uri.Host : uri.IdnHost; }
        catch (ArgumentException) { return null; }
        if (host.Length == 0 || !AsciiHost().IsMatch(host)) return null;
        var port = uri.IsDefaultPort ? "" : ":" + uri.Port.ToString(CultureInfo.InvariantCulture);
        // A quote could end the argument of the program that Windows starts.
        return (uri.Scheme + "://" + host + port + address[end..].Replace("\"", "%22", StringComparison.Ordinal), host);
    }

    private static bool Visible(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            // A lone surrogate arrives here as the replacement character.
            if (rune.Value is 0xFFFD or 0x034F or 0x115F or 0x1160 or 0x3164 or 0xFFA0 or
                >= 0x180B and <= 0x180F or >= 0xFE00 and <= 0xFE0F or >= 0xE0000 and <= 0xE0FFF)
                return false;
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or
                UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator or
                UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned)
                return false;
        }
        return true;
    }

    private static bool NamesAnotherHost(string text, string host)
    {
        // Text that takes long to search is not trusted, so the user decides.
        if (text.Length > AddressLimit) return true;
        try { return ShowsAnotherHost(text, host); }
        catch (RegexMatchTimeoutException) { return true; }
    }

    private static bool ShowsAnotherHost(string text, string host)
    {
        foreach (Match match in ShownAddress().Matches(text))
        {
            var shown = match.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', ']', '\'', '"');
            if (!shown.Contains("://", StringComparison.Ordinal)) shown = "https://" + shown;
            // An address that does not pass itself, such as one with user info, is not trusted either.
            if (Parse(shown) is not { } other || !string.Equals(Bare(other.Host), Bare(host), StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;

        static string Bare(string name) =>
            name.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? name[4..] : name;
    }

    [GeneratedRegex(@"^(\[[0-9A-Fa-f:.]+\]|[A-Za-z0-9._-]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex AsciiHost();

    // An address with a scheme, or a bare domain. Only common endings count, so that file names do not.
    [GeneratedRegex(@"https?://\S+|(?<![\p{L}\p{N}_./\\@-])(?:[\p{L}\p{M}\p{N}-]+\.)+" +
        @"(?:com|org|net|edu|gov|mil|int|info|biz|io|ai|app|dev|xyz|me|tv|eu|uk|us|de|fr|pl|nl|ch|se|it|es|br|in|au|ca|jp|cn|ru)" +
        @"(?![\p{L}\p{M}\p{N}_-]|\.[\p{L}\p{N}])(?:[:/?#]\S*)?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 250)]
    private static partial Regex ShownAddress();
}
