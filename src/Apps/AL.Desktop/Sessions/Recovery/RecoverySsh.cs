using Avalonia.Controls;
using Avalonia.Layout;

namespace AL.Desktop;

internal sealed class RecoverySsh(IPanes panes, PaneIdentities identities, IWindowLife life, IDialogs dialogs,
    INotices notices, ILayoutSaver layout, RecoveryButton button, Func<Exception, bool> expected,
    Func<ConnectionProfile, string> destinationOf, Func<Guid, Guid, ConnectionProfile, Task> reconnect)
{
    internal async Task ChooseSshProfileForPaneAsync(Guid tab, Guid id, Pane view)
    {
        if (life.Ending || panes.Views.GetValueOrDefault(id) != view) return;
        ConnectionProfile[] profiles;
        try { profiles = await Task.Run(() => ConnectionProfileStore.Open().List().Where(p => p.Protocol == ConnectionProtocol.Ssh).ToArray()); }
        catch (Exception failure) when (expected(failure))
        { notices.Post($"Could not load SSH profiles. {failure.Message}", NoticeSeverity.Failure); return; }
        if (life.Ending || panes.Views.GetValueOrDefault(id) != view) return;
        if (profiles.Length == 0) { notices.Post("No SSH profiles are available. Create one in Connections first.", NoticeSeverity.Warning); return; }
        var choices = new ComboBox { MinWidth = 360, ItemsSource = profiles.Select(p => $"{p.Name} · {destinationOf(p)}").ToArray(), SelectedIndex = 0 };
        var dialog = new Window { Title = "Choose SSH connection", Width = 480, Height = 190, CanResize = false,
            Content = new StackPanel { Margin = new Avalonia.Thickness(20), Spacing = 14, Children =
            {
                new TextBlock { Text = "Reconnect this pane using:" }, choices,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8,
                    Children = { button("Cancel"), button("Reconnect", WorkspaceButtonVariant.Primary) } }
            }} };
        var buttons = ((StackPanel)((StackPanel)dialog.Content!).Children[2]).Children;
        var cancel = (Button)buttons[0];
        var apply = (Button)buttons[1];
        cancel.IsCancel = apply.IsDefault = true;
        cancel.Click += (_, _) => dialogs.Close(dialog, false);
        apply.Click += (_, _) => dialogs.Close(dialog, choices.SelectedIndex >= 0);
        var selected = await dialogs.ShowAsync<bool>(dialog, () => choices.Focus());
        if (!selected || life.Ending || panes.Views.GetValueOrDefault(id) != view || choices.SelectedIndex < 0 || choices.SelectedIndex >= profiles.Length) return;
        await ReconnectSavedSshAsync(tab, id, view, profiles[choices.SelectedIndex]);
    }

    internal async Task ReconnectSavedSshAsync(Guid tab, Guid id, Pane view, ConnectionProfile? chosen = null)
    {
        if (life.Ending || panes.Views.GetValueOrDefault(id) != view ||
            identities.Saved.GetValueOrDefault(id) is not { } saved) return;
        var profileId = saved.ConnectionProfileId;
        ConnectionProfile? profile = chosen;
        if (profile is null && profileId is Guid expectedId)
        try { profile = await Task.Run(() => ConnectionProfileStore.Open().List().FirstOrDefault(item => item.Id == expectedId)); }
        catch (Exception failure) when (expected(failure))
        {
            notices.Post($"Could not load the saved SSH profile. {failure.Message}", NoticeSeverity.Failure);
            return;
        }
        if (life.Ending || panes.Views.GetValueOrDefault(id) != view || identities.Saved.GetValueOrDefault(id) != saved) return;
        if (profile is not { Protocol: ConnectionProtocol.Ssh } || !profile.IsValid())
        {
            notices.Post("The SSH profile is unavailable. Choose a connection for this pane or remove it.", NoticeSeverity.Warning);
            return;
        }
        var destination = destinationOf(profile);
        if (!string.Equals(destination, saved.ConnectionDestination, StringComparison.Ordinal) &&
            !await dialogs.ConfirmAsync("Review SSH destination", $"This profile now targets {destination}. Reconnect this pane to that destination?",
                "Reconnect", ConfirmationKind.Neutral)) return;
        if (life.Ending || panes.Views.GetValueOrDefault(id) != view || identities.Saved.GetValueOrDefault(id) != saved) return;
        await reconnect(tab, id, profile);
        if (panes.Views.GetValueOrDefault(id) != view && panes.Views.ContainsKey(id))
        {
            identities.Saved[id] = saved with { ConnectionProfileId = profile.Id, ConnectionDestination = destination };
            layout.Changed();
        }
    }
}
