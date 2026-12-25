/// <summary>Texts with a banned word that nobody reads as a label. Each entry says why it stays.</summary>
internal static class VocabularyAllowList
{
    private const string Switch = "Command-line switch";
    private const string Data = "File or folder name of stored data";
    private const string Id = "Settings field or command id";
    private const string Name = "Control name";
    private const string StoredName = "Default name of a stored session, matched to replace it";
    private const string Alias = "Search alias: the old word still finds the command";

    internal static readonly (string File, string Literal, string Reason)[] Entries =
    [
        ("Commands/SessionPalette.cs", "rename workspace", Alias),
        ("Commands/SessionPalette.cs", "choose admission domain", Alias),
        ("Commands/SessionPalette.cs", "profile new tab {}", Alias),
        ("Commands/ShellAction.cs", "new tab", Alias),
        ("Commands/ShellAction.cs", "sidebar toggle session overview", Alias),
        ("Commands/TerminalWindow.Commands.cs", "close tab detach", Alias),
        ("Commands/TerminalWindow.Commands.cs", "detach keep running close pane", Alias),
        ("Commands/TerminalWindow.Commands.cs", "open saved workspace layout resume", Alias),
        ("Commands/TerminalWindow.Commands.cs", "open pane workspace", Alias),
        ("Commands/TerminalWindow.Commands.cs", "sessions.domain", Id),
        ("Commands/TerminalWindow.Commands.cs", "claim write writer", Alias),
        ("Commands/TerminalWindow.Commands.cs", "read only snapshot", Alias),
        ("Commands/TerminalWindow.Commands.cs", "detach panel", Alias),
        ("Commands/TerminalWindow.PaletteTargets.cs", "dashboard overview", Alias),
        ("Commands/TerminalWindow.PaletteTargets.cs", "switch workspace", Alias),
        ("Commands/WorkspaceCloseTarget.cs", "detach panel", Alias),
        ("Commands/WorkspacePalette.cs", "resource manager project budgets cpu limits", Alias),
        ("Program.cs", "--workspace-probe", Switch),
        ("Program.cs", "--snapshot-probe", Switch),
        ("Sessions/Overview/OverviewTerminalRow.cs", "Overview{}_{}", Name),
        ("Sessions/Overview/SessionOverviewView.cs", "Overview", Name),
        ("Sessions/Overview/SessionOverviewView.cs", "Overview{}_{}", Name),
        ("Settings/SessionsPage.cs", "sessions.domain", Id),
        ("Settings/SettingsChange.cs", "sessions.domain", Id),
        ("Settings/SettingsFieldCatalog.cs", "terminal font size DIP", Alias),
        ("Settings/SettingsFieldCatalog.cs", "admission domain standard small", Alias),
        ("Settings/SettingsFieldCatalog.cs", "sessions.domain", Id),
        ("Settings/SettingsFieldCatalog.cs", "settings.domain", Id),
        ("Settings/SettingsFieldCatalog.cs", "admission domain limits", Alias),
        ("Settings/TerminalWindow.Settings.cs", "sessions.domain", Id),
        ("Settings/TerminalWindow.SettingsChoices.cs", "sessions.domain", Id),
        ("Workspaces/Catalog/SessionSummary.cs", "Workspace {}", StoredName),
        ("Workspaces/Screens/TerminalWindow.Screens.cs", "observe mirror terminal", Alias),
        ("Workspaces/Snapshots/TerminalWindow.Snapshots.cs", "--snapshot-probe", Switch),
        ("Workspaces/WorkspaceStorage.cs", "last-workspace", Data),
        ("Workspaces/WorkspaceStorage.cs", "workspaces.db", Data),
        ("Workspaces/WorkspaceStorage.cs", "Workspaces", Data),
        ("Workspaces/WorkspaceStorage.cs", "AL-workspace-tests", Data)
    ];
}
