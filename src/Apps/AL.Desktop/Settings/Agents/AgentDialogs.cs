using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace AL.Desktop;

/// <summary>What the accounts page asks the window that hosts it.</summary>
/// <param name="PickFolder">Returns the chosen path, or null when nothing was chosen.</param>
internal sealed record AgentDialogs(Func<string, string, Task<bool>> ConfirmDetach, Func<string, Task<string?>>? PickFolder)
{
    // Without a window nothing can be confirmed, so nothing is removed.
    internal static AgentDialogs Unavailable { get; } = new((_, _) => Task.FromResult(false), null);

    internal static AgentDialogs For(Window owner, Func<TerminalTheme> theme) => new(
        (title, message) => ConfirmationDialog.ShowAsync(owner, theme(), title, message, "Detach", ConfirmationKind.Destructive),
        owner.StorageProvider.CanPickFolder ? title => PickAsync(owner, title) : null);

    private static async Task<string?> PickAsync(Window owner, string title)
    {
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title, AllowMultiple = false
        });
        if (folders.Count == 0) return null;
        using var folder = folders[0];
        return folder.TryGetLocalPath();
    }
}
