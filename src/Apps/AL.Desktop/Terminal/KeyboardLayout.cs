using System.Runtime.InteropServices;
using Avalonia.Input;
using Avalonia.Win32.Input;

namespace AL.Desktop;

/// <summary>
/// Asks Windows what a key types in the active layout. A key event does not say so while Control is held: its
/// symbol is then empty or a control character.
/// </summary>
internal static partial class KeyboardLayout
{
    private const int ShiftKey = 0x10;
    private const int ControlKey = 0x11;
    private const int AltKey = 0x12;
    // Leaves a pending dead key as it is.
    private const uint KeepState = 4;

    internal static unsafe char? Character(Key key, bool shifted)
    {
        var state = stackalloc byte[256];
        new Span<byte>(state, 256).Clear();
        if (shifted) state[ShiftKey] = 0x80;
        return Typed(key, state);
    }

    /// <summary>AltGr reaches a program as Control with Alt.</summary>
    internal static unsafe bool TypesWithAltGr(Key key, bool shifted)
    {
        var state = stackalloc byte[256];
        new Span<byte>(state, 256).Clear();
        state[ControlKey] = state[AltKey] = 0x80;
        if (shifted) state[ShiftKey] = 0x80;
        return Typed(key, state) is not null;
    }

    private static unsafe char? Typed(Key key, byte* state)
    {
        var virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (virtualKey == 0) return null;
        var typed = stackalloc char[4];
        var count = ToUnicodeEx(virtualKey, 0, state, typed, 4, KeepState, GetKeyboardLayout(0));
        // A dead key answers -1 and still names its character.
        return count is 1 or -1 && !char.IsControl(typed[0]) ? typed[0] : null;
    }

    [LibraryImport("user32.dll")]
    private static unsafe partial int ToUnicodeEx(uint virtualKey, uint scanCode, byte* state, char* text,
        int capacity, uint flags, nint layout);

    [LibraryImport("user32.dll")]
    private static partial nint GetKeyboardLayout(uint thread);
}
