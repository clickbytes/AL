using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;

namespace AL.Desktop;

/// <summary>The dialogs of a window whose content is an <see cref="AlDialogHost"/>.</summary>
internal sealed class WindowDialogs(Window owner, Func<TerminalTheme> theme) : IDialogs
{
    private AlDialogHost Host => AlDialogHost.For(owner);

    public TerminalTheme Theme => theme();
    public Size Area => owner.ClientSize;
    public bool IsOpen => Host.IsOpen;
    public bool CanOpen => owner.IsVisible && !IsOpen;
    public bool Contains(Window dialog) => Host.Contains(dialog);

    public Task<T> ShowAsync<T>(Window dialog, Action? opened = null, Action<KeyEventArgs>? keyDown = null,
        bool cancelOutside = false) => Host.ShowAsync<T>(dialog, Theme, opened, cancelOutside, keyDown);

    public void Close(Window dialog, object? result = null) => Host.Close(dialog, result);

    public Task<bool> ConfirmAsync(string title, string message, string action, ConfirmationKind kind,
        WorkspaceIcon? icon = null) => ConfirmationDialog.ShowAsync(owner, Theme, title, message, action, kind, icon);

    public IStorageProvider Storage => owner.StorageProvider;

    public async Task<string?> PickFolderAsync(string title, string? proposed = null)
    {
        if (!Storage.CanPickFolder) return null;
        using var start = proposed is null ? null : await Storage.TryGetFolderFromPathAsync(proposed);
        var folders = await Storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title, AllowMultiple = false, SuggestedStartLocation = start
        });
        if (folders.Count == 0) return null;
        using var folder = folders[0];
        return folder.TryGetLocalPath();
    }
}
