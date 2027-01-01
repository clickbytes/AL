using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>Pick an account for the exact folder shown by Files. AgentStartFlow handles the launch checks.</summary>
internal static class FileAgentDialog
{
    internal static async Task<Guid?> ChooseAsync(IDialogs dialogs, AgentAccounts agents, AgentSignInStates signIns, string folder)
    {
        var profiles = agents.CommandProfiles();
        if (profiles.Count == 0) return null;
        var accounts = new ComboBox
        {
            Name = "FilesAgentAccount", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = profiles.Select(profile => $"{profile.AdapterName} · {profile.ProfileName} · " +
                AccountMenu.State(signIns.LastKnown(profile.ProfileId))).ToArray(),
            PlaceholderText = "Choose an agent account",
            SelectedIndex = profiles.Count == 1 ? 0 : -1
        };
        AutomationProperties.SetName(accounts, "Agent account");
        var cancel = WorkspaceButtonStyle.CreateAction("Cancel", WorkspaceButtonVariant.Secondary);
        var start = WorkspaceButtonStyle.CreateAction("Start", WorkspaceButtonVariant.Primary);
        start.Name = "FilesStartAgent";
        start.IsEnabled = accounts.SelectedIndex >= 0;
        accounts.SelectionChanged += (_, _) => start.IsEnabled = accounts.SelectedIndex >= 0;
        cancel.IsCancel = true;
        var dialog = new Window
        {
            Title = "Start agent here", Width = 440, SizeToContent = SizeToContent.Height,
            Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 12, Children =
                {
                    new TextBlock { Text = folder, TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse(dialogs.Theme.Text) },
                    new TextBlock { Text = "Agent account", Foreground = Brush.Parse(dialogs.Theme.Text) },
                    accounts,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                        HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, start } }
                }
            }
        };
        cancel.Click += (_, _) => dialogs.Close(dialog);
        start.Click += (_, _) =>
        {
            var index = accounts.SelectedIndex;
            if (index >= 0 && index < profiles.Count)
                dialogs.Close(dialog, profiles[index].ProfileId);
        };
        return await dialogs.ShowAsync<Guid?>(dialog, () => accounts.Focus());
    }
}
