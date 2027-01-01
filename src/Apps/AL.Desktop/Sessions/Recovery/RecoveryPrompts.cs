using AL.Agents;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;

namespace AL.Desktop;

internal enum OpenConversationAction { Cancel, GoToPane, Copy }

internal sealed class RecoveryPrompts(IDialogs dialogs, INotices notices, ThemeBrushes brushes,
    CliLaunchDialogs cli, RecoveryButton button)
{
    internal async Task<(Guid ProfileId, bool Save)?> ChooseRecoveryAccountAsync(string tool,
        IReadOnlyList<AgentProfile> profiles)
    {
        var accounts = RecoveryAccounts.For(tool, profiles);
        if (accounts.Length == 0)
        {
            notices.Post(RecoveryAccounts.NoAccount(tool) + " Nothing was started.", NoticeSeverity.Warning);
            return null;
        }
        var choices = new ComboBox
        {
            Name = "ResumeAccount", MinWidth = 320,
            ItemsSource = accounts.Select(profile => new RecoveryAccountChoice(profile.Id, profile.Name)).ToArray()
        };
        AutomationProperties.SetName(choices, "Account");
        var save = new CheckBox { Name = "SaveResumeAccount", Content = "Remember this account for this session", IsChecked = true, Foreground = brushes.Text };
        var cancel = button("Cancel");
        cancel.IsCancel = true;
        var resume = button("Resume", WorkspaceButtonVariant.Primary);
        resume.Name = "ResumeOnAccount";
        resume.IsEnabled = false;
        var content = new StackPanel
        {
            Margin = new Thickness(18), Spacing = 10,
            Children =
            {
                CliLaunchDialogs.Line("These settings name no account. Choose the account that started the conversation.", brushes.Text),
                choices, save, CliLaunchDialogs.Actions(cancel, resume)
            }
        };
        var dialog = cli.Dialog("Choose account", 440, content);
        dialog.SizeToContent = SizeToContent.Height;
        choices.SelectionChanged += (_, _) => resume.IsEnabled = choices.SelectedItem is RecoveryAccountChoice;
        cancel.Click += (_, _) => dialogs.Close(dialog);
        resume.Click += (_, _) =>
        {
            if (choices.SelectedItem is RecoveryAccountChoice { ProfileId: { } profile })
                dialogs.Close(dialog, (ValueTuple<Guid, bool>?)(profile, save.IsChecked == true));
        };
        return await dialogs.ShowAsync<(Guid, bool)?>(dialog, () => choices.Focus());
    }

    internal async Task<OpenConversationAction> AskAboutOpenConversationAsync(bool shown)
    {
        var cancel = button("Cancel");
        cancel.IsCancel = true;
        var copy = button("Continue in a copy",
            shown ? WorkspaceButtonVariant.Secondary : WorkspaceButtonVariant.Primary);
        copy.Name = "ContinueConversationCopy";
        var go = button("Go to open pane", WorkspaceButtonVariant.Primary);
        go.Name = "GoToConversationPane";
        go.IsVisible = shown;
        var content = new StackPanel
        {
            Margin = new Thickness(18), Spacing = 12,
            Children =
            {
                CliLaunchDialogs.Line(shown ? "This conversation is already open in another pane."
                    : "This conversation is already running in a terminal that no window shows. Open it from Explorer.", brushes.Text),
                CliLaunchDialogs.Line("A copy continues from the same point and leaves the original unchanged.", brushes.Muted),
                CliLaunchDialogs.Actions(cancel, copy, go)
            }
        };
        var dialog = cli.Dialog("Conversation already open", 440, content);
        dialog.SizeToContent = SizeToContent.Height;
        cancel.Click += (_, _) => dialogs.Close(dialog, OpenConversationAction.Cancel);
        copy.Click += (_, _) => dialogs.Close(dialog, OpenConversationAction.Copy);
        go.Click += (_, _) => dialogs.Close(dialog, OpenConversationAction.GoToPane);
        return await dialogs.ShowAsync<OpenConversationAction>(dialog, () => cancel.Focus());
    }
}
