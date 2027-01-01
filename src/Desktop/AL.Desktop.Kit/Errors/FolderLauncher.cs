using System.Diagnostics;

namespace AL.Desktop;

internal static class FolderLauncher
{
    internal static ProcessStartInfo Prepare(string folder, bool create = true)
    {
        var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
        start.ArgumentList.Add(create ? Directory.CreateDirectory(folder).FullName : Path.GetFullPath(folder));
        return start;
    }

    internal static void Open(string folder, bool create = true)
    {
        using var _ = Process.Start(Prepare(folder, create));
    }
}
