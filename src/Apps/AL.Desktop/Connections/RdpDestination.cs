using System.Net;
using System.Net.Sockets;

namespace AL.Desktop;

internal static class RdpDestination
{
    internal static string? NormalizeHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host) || host.Any(char.IsControl) || host.Any(char.IsWhiteSpace))
            return null;

        if (host.Contains(':'))
        {
            if (!IPAddress.TryParse(host, out var address) || address.AddressFamily != AddressFamily.InterNetworkV6)
                return null;
            return address.ToString();
        }

        if (host.Length > 253 || host[0] == '-' || host[^1] == '-' ||
            host.Contains('/') || host.Contains('\\') || host.Contains('[') || host.Contains(']'))
            return null;

        if (IPAddress.TryParse(host, out var ip))
        {
            if (ip.AddressFamily != AddressFamily.InterNetwork || ip.ToString() != host)
                return null;
            return ip.ToString();
        }

        if (host.All(c => char.IsAsciiDigit(c) || c == '.')) return null;
        var labels = (host.EndsWith('.') ? host[..^1] : host).Split('.');
        if (labels.Length == 0 || labels.Any(label => label.Length is < 1 or > 63 || label[0] == '-' || label[^1] == '-' ||
                label.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-')))
            return null;
        return host;
    }
}
