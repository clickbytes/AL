using AL.Workspaces;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private Task OpenSavedDeletionAsync(bool session)
    {
        if (!closing) tools.Open(session ? "Sessions" : "Layouts");
        return Task.CompletedTask;
    }

    private async Task<string> DeleteSavedLayoutAsync(WorkspaceSnapshotInfo entry)
    {
        if (closing || entry.WorkspaceId != Workspace.Id || entry.Kind != WorkspaceSnapshotKind.Named)
            return "This saved layout is unavailable.";
        if (!await ConfirmAsync("Delete saved layout?",
            $"Delete “{entry.Name ?? "Saved layout"}”? Running terminals stay open.", "Delete saved layout", ConfirmationKind.Destructive, WorkspaceIcon.Trash))
            return "Saved layout kept.";
        if (closing || tools.Current != "Layouts") return "Saved layout kept.";
        return await Task.Run(() => WorkspaceStorage.Open().Delete(entry.Id, entry.WorkspaceId))
            ? "Saved layout deleted." : "This saved layout was already removed.";
    }

    private async Task<string> DeleteSavedSessionAsync(WorkspaceCatalogEntry entry)
    {
        bool IsOpen() => Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime &&
            lifetime.Windows.OfType<TerminalWindow>().Any(window => window.Workspace.Id == entry.WorkspaceId);

        if (closing || IsOpen()) return "Close the session windows before deleting their saved record.";
        if (!await ConfirmAsync("Delete saved session?",
            $"Delete “{WorkspaceCatalogView.DisplayName(entry)}” and its saved layouts? Running terminals stay open.",
            "Delete saved session", ConfirmationKind.Destructive, WorkspaceIcon.Trash)) return "Saved session kept.";
        if (closing || tools.Current != "Sessions" || IsOpen()) return "Saved session kept.";
        return await Task.Run(() => WorkspaceStorage.Catalog().DeleteSavedSession(entry))
            ? "Saved session deleted." : "This saved session changed. Review it again.";
    }
}
