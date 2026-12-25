using System.Runtime.InteropServices;

namespace AL.Desktop;

/// <summary>The system sound for a bell, at most once per second for all windows.</summary>
internal static partial class BellSound
{
    private static long? played;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MessageBeep(uint type);

    internal static void Play()
    {
        var now = Environment.TickCount64;
        if (!OperatingSystem.IsWindows() || now - played < 1000) return;
        played = now;
        MessageBeep(0);
    }
}
