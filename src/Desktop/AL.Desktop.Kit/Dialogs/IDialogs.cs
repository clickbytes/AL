using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;

namespace AL.Desktop;

/// <summary>
/// The dialogs of one window, for code that is not the window. A dialog covers the window, and only one is open at a
/// time: another one that is shown meanwhile ends at once with the default result.
/// </summary>
internal interface IDialogs
{
    TerminalTheme Theme { get; }

    /// <summary>The size of the window. A long dialog takes its height from it.</summary>
    Size Area { get; }

    bool IsOpen { get; }

    /// <summary>Whether the window is shown and has no dialog open.</summary>
    bool CanOpen { get; }

    /// <summary>Whether this dialog is the open one. Work that ends later asks before it changes the dialog.</summary>
    bool Contains(Window dialog);

    Task<T> ShowAsync<T>(Window dialog, Action? opened = null, Action<KeyEventArgs>? keyDown = null,
        bool cancelOutside = false);

    /// <summary>Closes the dialog if it is the open one.</summary>
    void Close(Window dialog, object? result = null);

    Task<bool> ConfirmAsync(string title, string message, string action, ConfirmationKind kind,
        WorkspaceIcon? icon = null);

    IStorageProvider Storage { get; }

    /// <param name="proposed">Where the picker opens. The user still chooses.</param>
    /// <returns>A local folder, or null when none was chosen.</returns>
    Task<string?> PickFolderAsync(string title, string? proposed = null);
}
