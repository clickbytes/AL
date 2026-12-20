using System.Diagnostics;

namespace AL.Desktop;

internal static class DevFolderLauncher
{
    // Creates the dev folder and shows it in Explorer.
    internal static string Open()
    {
        var folder = Directory.CreateDirectory(DevMode.Directory).FullName;
        var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
        start.ArgumentList.Add(folder);
        using var _ = Process.Start(start);
        return folder;
    }
}
