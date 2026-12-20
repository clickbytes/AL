using System.Net;

namespace AL.Session.Contracts;

/// <summary>A host, SSH config alias, or address passed as one OpenSSH destination.</summary>
public sealed record SshDestination(string Host, string? User = null, int? Port = null)
{
    public bool IsValid => IsValidShape(this);

    public static bool IsValidShape(SshDestination? value)
    {
        if (value is null || string.IsNullOrWhiteSpace(value.Host) || value.Host.Length > 255 ||
            value.Host.Any(char.IsControl) || value.Host[0] == '-' || value.Host.Contains('/') ||
            value.Host.Contains('\\') || value.Host.Any(char.IsWhiteSpace)) return false;
        if (value.Port is < 1 or > 65535) return false;
        if (value.User is { } user && (user.Length is 0 or > 256 || user[0] == '-' || user.Contains('@') ||
            user.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))))
            return false;

        var host = value.Host;
        if (host.StartsWith('[') || host.EndsWith(']'))
        {
            if (!(host.StartsWith('[') && host.EndsWith(']')) ||
                !IPAddress.TryParse(host[1..^1], out var bracketed) || bracketed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6)
                return false;
            return true;
        }
        if (IPAddress.TryParse(host, out _)) return true;
        return host.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');
    }
}
