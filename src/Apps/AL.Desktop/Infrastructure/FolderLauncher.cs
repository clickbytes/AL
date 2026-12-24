using System.Diagnostics;

namespace AL.Desktop;

internal static class FolderLauncher
{
    /// <summary>Creates the folder, which may not exist yet, and names it for Explorer.</summary>
    internal static ProcessStartInfo Prepare(string folder)
    {
        var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
        start.ArgumentList.Add(Directory.CreateDirectory(folder).FullName);
        return start;
    }

    internal static void Open(string folder)
    {
        using var _ = Process.Start(Prepare(folder));
    }
}
