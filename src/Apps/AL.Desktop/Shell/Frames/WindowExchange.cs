using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>
/// Puts one window in the place of another on the desktop. Avalonia goes on treating the hidden window as open: its
/// own Hide would end the rendering, drop the owned windows and run the start of the window again at the next Show.
/// </summary>
internal static partial class WindowExchange
{
    private const int HideCommand = 0;
    private const int ShowMaximized = 3;
    private const int ShowWithoutActivation = 8;
    private const int RestoreCommand = 9;
    private const uint KeepOrder = 0x4;
    private const uint KeepInactive = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    private struct Area
    {
        internal int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Placement
    {
        internal uint Size, Flags;
        internal int Command, MinimizedX, MinimizedY, MaximizedX, MaximizedY;
        internal Area Normal;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint window, int command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowOwnedPopups(nint window, [MarshalAs(UnmanagedType.Bool)] bool show);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsZoomed(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out Area area);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowPlacement(nint window, ref Placement placement);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPlacement(nint window, in Placement placement);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    /// <summary>Gives a window that was never shown the place of another one, so that it does not jump there.</summary>
    internal static void Prepare(WindowPlace joining, WindowPlace shown)
    {
        var (window, place) = (joining.View, shown.View);
        if (place.WindowState == WindowState.Minimized) return;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Position = place.Position;
        if (place.WindowState == WindowState.Normal) (window.Width, window.Height) = (place.Width, place.Height);
        joining.TakeState(place.WindowState);
    }

    /// <summary>Shows a window where the other one is, and only then hides that one, so that the desktop never shows through.</summary>
    internal static void Replace(WindowPlace left, WindowPlace taken)
    {
        var (outgoing, incoming) = (left.View, taken.View);
        if (Handle(outgoing) is not { } old || Handle(incoming) is not { } next) return;
        // A minimized window has no place of its own to hand over.
        if (IsIconic(old)) ShowWindow(old, RestoreCommand);
        var state = outgoing.WindowState;
        var fixedPlace = state != WindowState.FullScreen;
        if (fixedPlace && incoming.WindowState != WindowState.FullScreen)
        {
            var placement = new Placement { Size = (uint)Marshal.SizeOf<Placement>() };
            if (GetWindowPlacement(old, ref placement))
            {
                placement.Command = IsWindowVisible(next) ? placement.Command : HideCommand;
                SetWindowPlacement(next, placement);
            }
        }
        Reveal(next);
        taken.TakeState(state);
        if (state == WindowState.Maximized && !IsZoomed(next)) ShowWindow(next, ShowMaximized);
        // Avalonia keeps a maximized window clear of the taskbar by its size, which a placement does not carry.
        if (fixedPlace && GetWindowRect(old, out var wanted) && GetWindowRect(next, out var actual) && !wanted.Equals(actual))
            SetWindowPos(next, 0, wanted.Left, wanted.Top, wanted.Right - wanted.Left, wanted.Bottom - wanted.Top,
                KeepOrder | KeepInactive);
        Hide(outgoing);
    }

    internal static void Hide(Window window)
    {
        if (Handle(window) is not { } handle) return;
        ShowOwnedPopups(handle, false);
        ShowWindow(handle, HideCommand);
    }

    /// <summary>Shows a hidden window again where it was.</summary>
    internal static void Show(Window window)
    {
        if (Handle(window) is { } handle) Reveal(handle);
    }

    /// <summary>What the desktop shows. Null when the window is hidden or has no native window.</summary>
    internal static (int Left, int Top, int Right, int Bottom, bool Maximized)? PlaceOf(Window window) =>
        Handle(window) is { } handle && IsWindowVisible(handle) && GetWindowRect(handle, out var area)
            ? (area.Left, area.Top, area.Right, area.Bottom, IsZoomed(handle)) : null;

    private static void Reveal(nint window)
    {
        ShowWindow(window, ShowWithoutActivation);
        ShowOwnedPopups(window, true);
    }

    // A headless window has another kind of handle.
    private static nint? Handle(Window window) =>
        OperatingSystem.IsWindows() && window.TryGetPlatformHandle() is { HandleDescriptor: "HWND" } handle
            ? handle.Handle : null;
}
