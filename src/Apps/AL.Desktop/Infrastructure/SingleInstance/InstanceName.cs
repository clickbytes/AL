using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace AL.Desktop;

/// <summary>
/// The name by which the processes of one user find each other. It follows the data and not the program, so that two
/// builds which write the same files meet too. A window cannot open in another Windows session, so each has its own.
/// </summary>
internal static class InstanceName
{
    internal static string Current() => For(DesktopDataFolder.Root, DesktopDataFolder.Instance);

    internal static string For(string dataFolder, Guid instance)
    {
        using var identity = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataFolder)).ToUpperInvariant();
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder)))[..24];
        return $"AL-Desktop-{identity.User!.Value}-{process.SessionId}-{key}-{instance:N}";
    }
}
