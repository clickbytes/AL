using System.ComponentModel;

namespace AL.Desktop;

internal sealed class FileLocations(IActivePane active, IDialogs dialogs, INotices notices, FileBrowser browser,
    FolderTerminals terminals, AgentAccounts accounts, AgentSignInStates signIns,
    Func<string, Func<bool>, Task> createSession, Func<AgentLaunch, Task> launch)
{
    internal bool Enabled => browser.Enabled;
    internal Func<bool> CaptureAccess() => browser.CaptureAccess();

    // A terminal click only navigates or reads text. Opening a program requires a separate action.
    internal Task OpenLocationAsync(TerminalLocation location, bool isFolder)
    {
        if (!Enabled) return Task.CompletedTask;
        if (!isFolder) return RunLocationActionAsync(location, false, FileAction.Preview);
        RevealLocation(location, true);
        return Task.CompletedTask;
    }

    internal void RevealLocation(TerminalLocation location, bool isFolder)
    {
        if (!Enabled) return;
        if (browser.View.Busy) { notices.Refuse(CommandAvailability.Busy); return; }
        try
        {
            browser.Reveal(LocationFolder(location, isFolder), isFolder ? null : location.Path);
        }
        catch (Exception failure) when (CanReport(failure)) { notices.Refuse(failure.Message); }
    }

    internal async Task RunLocationActionAsync(TerminalLocation location, bool isFolder, FileAction action)
    {
        if (action == FileAction.Preview && !Enabled) return;
        try
        {
            switch (action)
            {
                case FileAction.Preview when !isFolder:
                    await FilesActions.PreviewAsync(dialogs, location, browser.Capture());
                    break;
                case FileAction.Edit when !isFolder:
                    await FilesActions.EditAsync(location.Path);
                    break;
                default:
                    await RunFolderActionAsync(LocationFolder(location, isFolder), action);
                    break;
            }
        }
        catch (Exception failure) when (CanReport(failure)) { notices.Refuse(failure.Message); }
    }

    internal static bool CanReport(Exception failure) => failure is IOException or UnauthorizedAccessException
        or Win32Exception or ArgumentException or NotSupportedException;

    private static string LocationFolder(TerminalLocation location, bool isFolder)
    {
        if (isFolder)
        {
            LocalFiles.CheckFolder(location.Path);
            return location.Path;
        }
        LocalFiles.CheckFile(location.Path);
        return Path.GetDirectoryName(location.Path)!;
    }

    internal async Task RunFolderActionAsync(string folder, FileAction action, Func<bool>? allowed = null)
    {
        var pane = active.Capture();
        bool Current() => pane() && allowed?.Invoke() != false;
        if (!Current()) { notices.Refuse(CommandAvailability.Outdated); return; }
        switch (action)
        {
            case FileAction.Terminal:
                await terminals.OpenShellHereAsync(folder);
                break;
            case FileAction.Split:
                await terminals.OpenFolderSplitAsync(folder);
                break;
            case FileAction.Session:
                await createSession(folder, Current);
                break;
            case FileAction.Agent:
                if (await FileAgentDialog.ChooseAsync(dialogs, accounts, signIns, folder) is not { } account) return;
                if (!Current()) { notices.Refuse(CommandAvailability.Outdated); return; }
                LocalFiles.CheckFolder(folder);
                await launch(new AgentLaunch(account, Folder: folder));
                break;
            case FileAction.Explorer:
                FolderLauncher.Open(folder, create: false);
                break;
            default:
                notices.Refuse("Choose a file for this action.");
                break;
        }
    }
}
