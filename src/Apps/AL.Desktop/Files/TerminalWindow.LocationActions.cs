using System.ComponentModel;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    // A terminal click only navigates or reads text. Opening a program requires a separate action.
    private Task OpenLocationAsync(TerminalLocation location, bool isFolder)
    {
        if (!isFolder) return RunLocationActionAsync(location, false, FileAction.Preview);
        RevealLocation(location, true);
        return Task.CompletedTask;
    }

    private void RevealLocation(TerminalLocation location, bool isFolder)
    {
        if (files.Busy) { Refuse(CommandAvailability.Busy); return; }
        try
        {
            requestedLocation = (LocationFolder(location, isFolder), isFolder ? null : location.Path);
            tools.Open(FilesPage);
        }
        catch (Exception failure) when (LocationFailure(failure)) { Refuse(failure.Message); }
    }

    private async Task RunLocationActionAsync(TerminalLocation location, bool isFolder, FileAction action)
    {
        try
        {
            switch (action)
            {
                case FileAction.Preview when !isFolder:
                    await FilesActions.PreviewAsync(this, location, CaptureLocationTarget());
                    break;
                case FileAction.Edit when !isFolder:
                    await FilesActions.EditAsync(location.Path);
                    break;
                default:
                    await RunFolderActionAsync(LocationFolder(location, isFolder), action);
                    break;
            }
        }
        catch (Exception failure) when (LocationFailure(failure)) { Refuse(failure.Message); }
    }

    private static bool LocationFailure(Exception failure) => failure is IOException or UnauthorizedAccessException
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

    // The confirmed destination belongs to the originating terminal or Files overlay.
    private Func<bool> CaptureLocationTarget()
    {
        var current = CapturePaletteTarget(ActiveViewId);
        var page = tools.Current;
        return () => page == tools.Current && current();
    }

    private async Task RunFolderActionAsync(string folder, FileAction action)
    {
        switch (action)
        {
            case FileAction.Terminal:
                await OpenShellHereAsync(folder);
                break;
            case FileAction.Split:
                await OpenFolderSplitAsync(folder);
                break;
            case FileAction.Session:
                await CreateSessionAsync(null, folder, CaptureLocationTarget());
                break;
            case FileAction.Agent:
                var current = CaptureLocationTarget();
                if (await FileAgentDialog.ChooseAsync(Dialogs, Services.Accounts, Services.SignIns, folder) is not { } account) return;
                if (!current()) { Refuse(CommandAvailability.Outdated); return; }
                LocalFiles.CheckFolder(folder);
                await StartAgentAsync(new AgentLaunch(account, Folder: folder));
                break;
            case FileAction.Explorer:
                FolderLauncher.Open(folder, create: false);
                break;
            default:
                Refuse("Choose a file for this action.");
                break;
        }
    }
}
