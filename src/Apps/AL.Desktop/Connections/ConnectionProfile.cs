using AL.Session.Contracts;

namespace AL.Desktop;

internal enum ConnectionProtocol
{
    Ssh,
    Rdp
}

internal sealed record ConnectionProfile(
    Guid Id,
    string Name,
    ConnectionProtocol Protocol,
    string Host,
    string? User = null,
    int? Port = null)
{
    internal bool IsValid() =>
        Id != Guid.Empty && !string.IsNullOrWhiteSpace(Name) && Name.Trim() == Name && Name.Length <= 160 && !Name.Any(char.IsControl) &&
        !string.IsNullOrWhiteSpace(Host) && Host.Trim() == Host &&
        Protocol switch
        {
            ConnectionProtocol.Ssh => new SshDestination(Host, User, Port).IsValid,
            ConnectionProtocol.Rdp => User is null && RdpDestination.NormalizeHost(Host) is not null && ValidPort(),
            _ => false
        };

    private bool ValidPort() => Port is null || Port is >= 1 and <= 65535;
}
