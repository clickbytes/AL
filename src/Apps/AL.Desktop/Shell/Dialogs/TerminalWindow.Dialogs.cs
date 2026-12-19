using Avalonia.Controls;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    internal TerminalTheme DialogTheme => terminal.ColorTheme;

    internal Task<T> ShowAlDialogAsync<T>(Window dialog, Action? opened = null) =>
        AlDialogHost.For(this).ShowAsync<T>(dialog, terminal.ColorTheme, opened);

    internal bool IsAlDialogOpen(Window dialog) => AlDialogHost.For(this).Contains(dialog);

    internal void CloseAlDialog(Window dialog, object? result = null) => AlDialogHost.For(this).Close(dialog, result);
}
