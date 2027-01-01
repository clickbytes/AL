using Avalonia.Controls;
using static AL.Desktop.ProbeSteps;

namespace AL.Desktop;

internal static partial class WorkspaceSnapshotProbe
{
    private static async Task CheckArchiveAsync(TerminalWindow window, CancellationToken token)
    {
        var store = WorkspaceStorage.Archives();
        var id = window.Workspace.Id;
        Require(store.Read(id) is null, "No archive on normal navigation");
        await WaitAsync(() => window.Terminal.SearchFrame is { Alternate: false } && window.ActiveController.CanWrite,
            "Primary screen for archive", token);
        foreach (var choice in new[] { "Cancel", "Keep text" })
        {
            var pending = window.ArchiveTerminalAsync();
            await WaitAsync(() => ProbeDialog(window, "Keep the terminal text?") is not null, "Archive consent", token);
            Click(FindButton(ProbeDialog(window, "Keep the terminal text?")!, choice));
            await pending;
            Require((store.Read(id) is null) == (choice == "Cancel"), "Archive consent enforced");
        }
        await window.ViewArchiveAsync();
        var view = window.OwnedWindows.Single(w => w.Title == "Kept text · Read-only");
        Require(Named<TextBox>(view, "ArchiveText") is { IsReadOnly: true, Text.Length: > 0 }, "Read-only archive");
        view.Close();
        var remove = window.DeleteArchiveAsync();
        await WaitAsync(() => ProbeDialog(window, "Delete the kept text?") is not null, "Delete confirmation", token);
        Click(FindButton(ProbeDialog(window, "Delete the kept text?")!, "Delete kept text"));
        await remove;
        Require(store.Read(id) is null, "Archive removed");
    }
}
