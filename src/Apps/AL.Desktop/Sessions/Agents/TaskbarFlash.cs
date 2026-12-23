using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>Flashes a taskbar button until its window comes to the foreground. No sound and no focus change.</summary>
internal static partial class TaskbarFlash
{
    private const uint TrayButton = 0x2;
    private const uint UntilForeground = 0xC;

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        internal uint Size;
        internal nint Window;
        internal uint Flags;
        internal uint Count;
        internal uint Timeout;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FlashWindowEx(in FlashInfo info);

    internal static void Flash(Window window)
    {
        if (!OperatingSystem.IsWindows() || window.TryGetPlatformHandle() is not { } handle) return;
        FlashWindowEx(new FlashInfo
        {
            Size = (uint)Marshal.SizeOf<FlashInfo>(), Window = handle.Handle,
            Flags = TrayButton | UntilForeground, Count = uint.MaxValue
        });
    }
}
