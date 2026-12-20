using System.Diagnostics;

namespace AL.Desktop;

internal static class WindowsRdpLauncher
{
    internal static Process Start(ConnectionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Remote Desktop is available only on Windows.");

        var startInfo = CreateStartInfo(profile, Environment.GetFolderPath(Environment.SpecialFolder.System));
        return Process.Start(startInfo)
            ?? throw new InvalidOperationException("Windows could not start Remote Desktop.");
    }

    internal static ProcessStartInfo CreateStartInfo(ConnectionProfile profile, string systemDirectory)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentException.ThrowIfNullOrWhiteSpace(systemDirectory);
        if (profile.Protocol != ConnectionProtocol.Rdp)
            throw new ArgumentException("The profile must use the RDP protocol.", nameof(profile));
        if (profile.User is not null)
            throw new ArgumentException("RDP profiles do not include a remote username.", nameof(profile));
        if (!Path.IsPathFullyQualified(systemDirectory))
            throw new ArgumentException("The Windows system directory must be an absolute path.", nameof(systemDirectory));

        var host = RdpDestination.NormalizeHost(profile.Host) ?? throw new ArgumentException("Enter a valid RDP host.", nameof(profile));
        if (profile.Port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(profile), "The RDP port must be between 1 and 65535.");

        var destination = host.Contains(':')
            ? $"[{host}]"
            : host;
        if (profile.Port is int port) destination += $":{port}";

        var info = new ProcessStartInfo(Path.Combine(systemDirectory, "mstsc.exe"))
        {
            UseShellExecute = false
        };
        info.ArgumentList.Add($"/v:{destination}");
        return info;
    }
}
