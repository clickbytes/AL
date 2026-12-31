namespace AL.Desktop;

internal static class PortHint
{
    internal static int? Find(string text)
    {
        if (text.Length is < 3 or > 4096) return null;
        if (text.Contains("EADDRINUSE", StringComparison.OrdinalIgnoreCase))
        {
            var tail = text.AsSpan(text.LastIndexOf(':') + 1).TrimStart();
            var length = 0;
            while (length < tail.Length && char.IsAsciiDigit(tail[length])) length++;
            return length is > 0 and <= 5 && int.TryParse(tail[..length], out var port)
                && port is > 0 and <= 65535 ? port : null;
        }
        var uriText = text.Contains("://", StringComparison.Ordinal) ? text : "http://" + text;
        return Uri.TryCreate(uriText, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" &&
            uri.UserInfo.Length == 0 && (uri.IsLoopback || uri.Host == "0.0.0.0") && uri.Port > 0 ? uri.Port : null;
    }
}
