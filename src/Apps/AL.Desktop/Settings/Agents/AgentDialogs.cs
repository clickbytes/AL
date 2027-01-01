using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace AL.Desktop;

/// <summary>What the accounts page asks the window that hosts it.</summary>
/// <param name="PickFolder">Returns the chosen path, or null when nothing was chosen.</param>
/// <param name="SignIn">Starts the sign-in terminal of a profile. False when nothing was started.</param>
/// <param name="Start">Starts the agent of a profile on a new screen.</param>
/// <param name="StartElsewhere">As <paramref name="Start"/>, after the user chose another folder.</param>
/// <param name="ApproveProgram">Approves the program of an agent without starting it. False when nothing was approved.</param>
/// <param name="ProgramApproved">Tells the other pages that the program of an agent was approved.</param>
/// <param name="OpenFolder">Shows an existing folder. It creates none.</param>
internal sealed record AgentDialogs(Func<string, string, Task<bool>> ConfirmRemove, Func<string, Task<string?>>? PickFolder,
    Func<string, string, Task<bool>>? ConfirmSignIn = null, Func<Guid, Task<bool>>? SignIn = null,
    Func<Guid, Task>? Start = null, Func<Guid, Task>? StartElsewhere = null,
    Func<string, Task<bool>>? ApproveProgram = null, Action<string>? OpenFolder = null,
    Action<string>? ProgramApproved = null)
{
    // Without a window nothing can be confirmed, so nothing is removed.
    internal static AgentDialogs Unavailable { get; } = new((_, _) => Task.FromResult(false), null);

    internal static AgentDialogs For(Window owner, Func<TerminalTheme> theme)
    {
        var dialogs = new AgentDialogs(
            (title, message) => ConfirmationDialog.ShowAsync(owner, theme(), title, message, "Remove account",
                ConfirmationKind.Destructive),
            owner.StorageProvider.CanPickFolder ? title => PickAsync(owner, title) : null,
            (title, message) => ConfirmationDialog.ShowAsync(owner, theme(), title, message, "Sign in", ConfirmationKind.Destructive),
            OpenFolder: folder =>
            {
                if (Directory.Exists(folder)) FolderLauncher.Open(folder);
            });
        return owner is not TerminalWindow terminal ? dialogs : dialogs with
        {
            SignIn = async id => await terminal.StartAgentAsync(new AgentLaunch(id, AgentStartMode.SignIn)) is not null,
            Start = id => terminal.StartAgentAsync(new AgentLaunch(id)),
            StartElsewhere = id => terminal.StartAgentAsync(new AgentLaunch(id, AskFolder: true)),
            ApproveProgram = terminal.ApproveAgentProgramAsync,
            ProgramApproved = terminal.Services.Accounts.AnnounceApproval
        };
    }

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
