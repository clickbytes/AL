using System.Security;
using Microsoft.Win32;

namespace AL.Terminal;

internal sealed class ComputerShellLocations : IShellLocations
{
    public string SystemDirectory => Environment.SystemDirectory;
    public string ProgramFiles => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    public bool FileExists(string path) => File.Exists(path);

    // The machine hive only: a per-user installation can be replaced by any process of the user.
    public string? GitInstallPath => Read(() =>
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\GitForWindows");
        return key?.GetValue("InstallPath") as string;
    });

    // Value names show that a distribution is registered. Nothing about it is read.
    public bool HasWslDistribution => Read(() =>
    {
        using var root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
        return root is not null && root.GetSubKeyNames().Any(name =>
        {
            using var distribution = root.OpenSubKey(name);
            return distribution?.GetValueNames().Contains("DistributionName", StringComparer.OrdinalIgnoreCase) == true;
        });
    });

    private static T? Read<T>(Func<T> read)
    {
        try { return read(); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or SecurityException)
        {
            return default;
        }
    }
}
