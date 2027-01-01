using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Microsoft.VisualBasic.FileIO;

namespace AL.Desktop;

/// <summary>Window-owned prompts and handoffs to Windows. Opening a file can execute a program.</summary>
internal sealed class FilesActions(TerminalWindow owner, Func<IReadOnlyList<string>, Task> insert,
    Func<string, Task> shell, Func<Task<string?>> pickFolder)
{
    internal Task InsertAsync(IReadOnlyList<string> paths) => insert(paths);
    internal Task ShellAsync(string folder) => shell(folder);
    internal Task<string?> PickFolderAsync() => pickFolder();

    internal Task<bool> ConfirmTransferAsync(FileTransfer transfer) =>
        ConfirmationDialog.ShowAsync(owner, owner.Dialogs.Theme, $"{transfer.Action} files", transfer.Question,
            transfer.Action, transfer.Move ? ConfirmationKind.Destructive : ConfirmationKind.Neutral);

    internal Task<string?> FolderNameAsync() =>
        WorkspaceSnapshotDialog.NameAsync(owner.Dialogs, "New folder", "Folder name", "Create");

    internal async Task OpenAsync(string path)
    {
        if (!await ConfirmationDialog.ShowAsync(owner, owner.Dialogs.Theme, "Open with Windows",
            $"Open {path}?\n\nWindows may run a program. Only open files you trust.", "Open", ConfirmationKind.Destructive)) return;
        LocalFiles.CheckFile(path);
        using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    internal static Task EditAsync(string path)
    {
        LocalFiles.CheckFile(path);
        var notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        using var process = Process.Start(new ProcessStartInfo(notepad) { UseShellExecute = false, ArgumentList = { path } });
        return Task.CompletedTask;
    }

    internal async Task<bool> DeleteAsync(string path, BusyIndicator activity)
    {
        if (!await ConfirmationDialog.ShowAsync(owner, owner.Dialogs.Theme, "Delete file",
            $"Delete {path}?\n\nWindows will try to use the Recycle Bin. If it is unavailable, deletion can be permanent.",
            "Delete", ConfirmationKind.Destructive) || !owner.ShowingFiles) return false;
        using var pending = activity.Begin($"Deleting {Path.GetFileName(path)}…");
        // Windows shell dialogs need an STA. Keep the desktop dispatcher free
        // while the shell handles a slow volume or asks for additional input.
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { completion.SetResult(DeleteWithShell(path)); }
            catch (Exception failure) { completion.SetException(failure); }
        }) { Name = "Files · Recycle Bin" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return await completion.Task;
    }

    private static bool DeleteWithShell(string path)
    {
        LocalFiles.CheckFile(path);
        try
        {
            FileSystem.DeleteFile(path, UIOption.AllDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
            return true;
        }
        catch (OperationCanceledException) { return false; }
    }

    internal Task PreviewAsync(string path) => PreviewAsync(owner, new(path), () => owner.ShowingFiles);

    internal static async Task PreviewAsync(TerminalWindow owner, TerminalLocation location, Func<bool> current)
    {
        if (!location.Line.HasValue)
        {
            await QuickLook.ShowAsync(owner.Dialogs, location.Path, current);
            return;
        }
        var preview = await PreviewRead.RunAsync(owner.Dialogs, Path.GetFileName(location.Path),
            $"Reading line {location.Line}…", Task.Run(() => FileLocationPreview.Read(location)), current);
        if (preview is null || !current()) return;
        var close = WorkspaceButtonStyle.CreateThemed("Close", WorkspaceButtonVariant.Primary, owner.Dialogs.Theme);
        close.IsCancel = true;
        close.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(close, Dock.Bottom);
        var content = new SelectableTextBlock
        {
            Text = preview, Foreground = Brush.Parse(owner.Dialogs.Theme.Text),
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Consolas")
        };
        var viewer = new ScrollViewer { Content = content,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        var title = $"{Path.GetFileName(location.Path)} · Line {location.Line}" +
            (location.Column is { } column ? $", column {column}" : "");
        var dialog = new Window
        {
            Title = title, Width = 780, Height = 520,
            Content = new DockPanel
            {
                Margin = new Thickness(16), Children = { close, viewer }
            }
        };
        close.Click += (_, _) => owner.Dialogs.Close(dialog);
        await owner.Dialogs.ShowAsync<bool>(dialog, () => close.Focus());
    }
}
