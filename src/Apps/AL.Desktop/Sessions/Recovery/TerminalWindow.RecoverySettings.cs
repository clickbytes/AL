using System.Data.Common;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private static bool RecoveryError(Exception e) => TerminalArchiveMaintenance.Expected(e) ||
        e is DbException or NotSupportedException or COMException;

    private async Task<SessionRecoveryProfile?> ReadRecoveryProfileAsync()
    {
        var id = Workspace.Id;
        try
        {
            var profile = await Task.Run(() => SessionRecoveryProfile.Read(id));
            return closing || Workspace.Id != id ? null : profile;
        }
        catch (Exception e) when (RecoveryError(e))
        {
            Notify("Cannot read recovery settings. Review or clear them before starting.", NoticeSeverity.Failure);
            return null;
        }
    }

    internal async Task EditRecoverySettingsAsync()
    {
        var id = Workspace.Id;
        var name = Workspace.DisplayName;
        var saved = await ReadRecoveryProfileAsync();
        if (closing || id != Workspace.Id) return;
        var accounts = await ReadAgentProfilesAsync();
        if (closing || id != Workspace.Id) return;
        var folder = new TextBox { Name = "RecoveryFolder", Text = saved?.Folder ?? "", Watermark = "Local folder" };
        AutomationProperties.SetName(folder, "Recovery folder");
        var browse = ActionButton("Browse…");
        browse.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(browse, Dock.Right);
        string[] tools = ["", "codex", "claude", "ssh"];
        var tool = new ComboBox
        {
            Name = "RecoveryTool", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { "Shells only", "Codex", "Claude Code", "SSH connection" },
            SelectedIndex = Math.Max(0, Array.IndexOf(tools, saved?.Tool))
        };
        AutomationProperties.SetName(tool, "Optional tool");
        var reference = new TextBox { Name = "RecoveryReference", Text = saved?.Reference ?? "", MaxLength = 128 };
        AutomationProperties.SetName(reference, "Optional conversation UUID or required SSH host alias");
        var account = new ComboBox { Name = "RecoveryAccount", HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(account, "Account");
        var accountLabel = CliText("Account", Text);
        accountLabel.Name = "RecoveryAccountLabel";
        var accountField = new StackPanel { Spacing = 4, Children = { accountLabel, account } };
        var accountHint = CliText("", Muted);
        accountHint.Name = "RecoveryAccountHint";
        void RefreshAccounts()
        {
            var name = tools[Math.Max(0, tool.SelectedIndex)];
            accountField.IsVisible = account.IsVisible = accountHint.IsVisible = RecoveryAccounts.Uses(name);
            if (!account.IsVisible) return;
            var chosen = saved?.Tool == name ? saved.AgentProfileId : null;
            var choices = RecoveryAccounts.Choices(name, chosen, accounts ?? []);
            account.ItemsSource = choices;
            account.SelectedItem = choices.First(choice => choice.ProfileId == chosen);
            accountHint.Text = accounts is null ? "The accounts could not be read."
                : RecoveryAccounts.Explain(name, chosen, accounts);
        }
        void RefreshReference()
        {
            reference.IsVisible = tool.SelectedIndex > 0;
            reference.Watermark = tool.SelectedIndex == 3 ? "SSH host alias" : "Leave blank to choose a conversation in the CLI, or paste a UUID";
        }
        tool.SelectionChanged += (_, _) => { reference.Text = ""; RefreshReference(); RefreshAccounts(); };
        RefreshReference();
        RefreshAccounts();
        var cancel = ActionButton("Cancel");
        cancel.IsCancel = true;
        var clear = ActionButton("Clear settings");
        var save = ActionButton("Save settings", WorkspaceButtonVariant.Primary);
        var status = CliText(saved is null ? "The previous settings could not be read." : "", ThemeAlert);
        var content = new StackPanel
        {
            Margin = new Thickness(18), Spacing = 10,
            Children =
            {
                CliText(name ?? "This session", Text),
                CliText("Choose a local folder for the tool and to override the folder used when restarting saved shells.", Muted),
                new DockPanel { Children = { browse, folder } },
                CliText("Optional tool to offer after a restart. You approve it before it runs.", Text),
                new StackPanel { Spacing = 4, Children = { CliText("Agent", Text), tool } }, accountField, accountHint, reference,
                CliText("Only the folder, tool, account and reference are stored for this session, protected by your Windows account. No command history or passwords are saved.", Muted),
                status, CliActions(clear, cancel, save)
            }
        };
        var dialog = CliDialog("Folder and tool after a restart", 540, content);
        dialog.SizeToContent = SizeToContent.Height;
        browse.IsEnabled = StorageProvider.CanPickFolder;
        browse.Click += async (_, _) =>
        {
            try
            {
                var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                    { Title = "Choose recovery folder", AllowMultiple = false });
                if (folders.Count == 0) return;
                using var item = folders[0];
                if (Dialogs.Contains(dialog)) folder.Text = item.TryGetLocalPath() ?? "";
            }
            catch (Exception e) when (RecoveryError(e)) { status.Text = "The folder picker is unavailable."; }
        };
        clear.Click += (_, _) => Dialogs.Close(dialog, SessionRecoveryProfile.Empty);
        cancel.Click += (_, _) => Dialogs.Close(dialog);
        save.Click += (_, _) =>
        {
            var index = tool.SelectedIndex;
            if (index < 0) return;
            var profile = new SessionRecoveryProfile(folder.Text?.Trim() ?? "", tools[index],
                index == 0 ? "" : reference.Text?.Trim() ?? "",
                account.IsVisible ? (account.SelectedItem as RecoveryAccountChoice)?.ProfileId : null);
            if (profile == SessionRecoveryProfile.Empty) { status.Text = "Choose a folder or clear settings."; return; }
            try { profile.Validate(); Dialogs.Close(dialog, profile); }
            catch (InvalidDataException e) { status.Text = e.Message; }
        };
        var choice = await Dialogs.ShowAsync<SessionRecoveryProfile?>(dialog);
        if (choice is null || closing || Workspace.Id != id) return;
        try
        {
            await Task.Run(() => WorkspaceStorage.Recovery().Save(id, choice.Protect(id), name));
            Notify(choice == SessionRecoveryProfile.Empty ? "Recovery settings cleared." : "Recovery settings saved.", NoticeSeverity.Success);
        }
        catch (Exception e) when (RecoveryError(e)) { Notify("Cannot save recovery settings.", NoticeSeverity.Failure); }
    }

    private async Task StartSingleSavedProfileAsync(Guid tab, Guid pane)
    {
        var revision = navigation.Revision;
        var generation = controller.Generation;
        bool Current() => !closing && navigation.Revision == revision && controller.Generation == generation &&
            displayedTab == tab && !recoveringScreen;
        if (!Current() || await ReadRecoveryProfileAsync() is not { } settings || !Current()) return;
        if (!restoredPaneBindings.TryGetValue(pane, out var saved) || saved.ConnectionProfileId is not null) return;
        var folder = await TerminalFolders.ResolveAsync(saved.Session, settings.Folder);
        var hint = settings.Folder.Length == 0 ? "Check this folder suggested by terminal output. " : "";
        if (!Current() || folder.Length > 0 && !await Dialogs.ConfirmAsync("Start saved profile?",
            $"{hint}Start a new shell in {folder}? A terminal that another copy of AL still runs keeps running there.", "Start profile", ConfirmationKind.Neutral)) return;
        if (Current() && await ReadRecoveryProfileAsync() == settings && Current())
            await StartRestoredMainProfileAsync(tab, pane, () => Current() && restoredPaneBindings.GetValueOrDefault(pane) == saved, folder);
    }
}
