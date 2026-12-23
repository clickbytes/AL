using System.Diagnostics;

namespace AL.Desktop;

/// <summary>Opens an address that LinkPolicy has allowed, with the program that Windows has for it.</summary>
internal static class LinkLauncher
{
    internal static void Open(string target)
    {
        using var process = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }
}
