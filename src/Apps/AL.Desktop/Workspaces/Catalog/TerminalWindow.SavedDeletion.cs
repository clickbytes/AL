using AL.Workspaces;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private async Task<string> DeleteSavedLayoutAsync(WorkspaceSnapshotInfo entry)
    {
        if (closing) return "This saved layout is unavailable.";
        if (!await ConfirmAsync("Delete saved layout?",
            $"Delete “{SessionLayoutsSection.Title(entry)}”? Running terminals stay open.", "Delete saved layout",
            ConfirmationKind.Destructive, WorkspaceIcon.Trash))
            return "Saved layout kept.";
        if (closing || tools.Current != "Sessions") return "Saved layout kept.";
        return await Task.Run(() => WorkspaceStorage.Open().Delete(entry.Id, entry.WorkspaceId))
            ? "Saved layout deleted." : "This saved layout was already removed.";
    }

    private async Task<string> DeleteSavedSessionAsync(Guid id)
    {
        var entry = await Task.Run(() => WorkspaceStorage.Catalog().Find(id));
        if (entry is null) return "This saved session was already removed.";
        bool IsOpen() => SessionsInPaneWindows().Contains(id) ||
            Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime &&
            lifetime.Windows.OfType<TerminalWindow>().Any(window => window.Workspace.Id == id);

        if (closing || IsOpen()) return "Close the session windows before deleting their saved record.";
        if (!await ConfirmAsync("Delete saved session?",
            $"Delete “{SessionSummary.DisplayName(entry)}” and its saved layouts? Running terminals stay open.",
            "Delete saved session", ConfirmationKind.Destructive, WorkspaceIcon.Trash)) return "Saved session kept.";
        if (closing || tools.Current != "Sessions" || IsOpen()) return "Saved session kept.";
        return await Task.Run(() => WorkspaceStorage.Catalog().DeleteSavedSession(entry))
            ? "Saved session deleted." : "This saved session changed. Review it again.";
    }
}
