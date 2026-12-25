using AL.Desktop;
using Avalonia.Controls;

// The dialogs that need saved data or a page before they open.
internal sealed partial class TourStage
{
    internal void KeyboardShortcuts()
    {
        Settings("keyboard");
        DialogButton("SettingsShortcuts", "Keyboard shortcuts");
    }

    internal void DomainLimits()
    {
        Settings("sessions");
        DialogButton("SettingsDomainLimits", "Domain limits");
    }

    internal void AddConnection()
    {
        Tool("Connections");
        Activate(Find<Button>(button => button.Content as string == "Add connection" && button.IsEffectivelyVisible));
        ExpectDialog("Add connection");
    }

    internal void ViewArchive()
    {
        WorkspaceStorage.Archives().Save(Window.Workspace.Id,
            "PS C:\\code\\website> git status\nnothing to commit, working tree clean");
        Dialog("View archived terminal text", "Terminal archive · read only");
        // The two times of the heading are those of this run.
        Find<TextBlock>((Control)scene.Surface.Content!,
            block => block.Text?.StartsWith("Archived ", StringComparison.Ordinal) == true)
            .Text = "Archived <time> · expires <time>";
    }

    // An SSH alias, because the review of an agent needs its program on this computer.
    internal void ReviewSavedTool()
    {
        var profile = new SessionRecoveryProfile(scene.Computer.Data("website"), "ssh", "build-server");
        WorkspaceStorage.Recovery().Save(Window.Workspace.Id, profile.Protect(Window.Workspace.Id),
            Window.Workspace.DisplayName);
        Dialog("Review saved tool…", "Approve CLI launch");
    }
}
