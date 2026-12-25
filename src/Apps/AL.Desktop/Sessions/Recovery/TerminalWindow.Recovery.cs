using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    /// <param name="ended">The terminal of the pane has ended, so there is nothing to retry.</param>
    private void AddRecoveryActions(Guid tab, Guid id, WorkspacePaneView view, WorkspacePaneSnapshot binding,
        bool ended = false)
    {
        if (view.ContextMenu is not { } menu) return;
        menu.Items.Add(new Separator());
        menu.Items.Add(RecoveryMenuItem());
        if (!ended && binding.Session is { } link)
        {
            var retry = new MenuItem { Header = "Retry connection" };
            retry.Click += async (_, _) => await RetryObserverAsync(tab, id, view, link);
            menu.Items.Add(retry);
        }
        if (binding.ConnectionProfileId is not null || view.ConnectionEnded)
        {
            Task Reconnect() => ReconnectSavedSshAsync(tab, id, view);
            var reconnect = new MenuItem { Header = "Reconnect SSH profile" };
            reconnect.Click += async (_, _) => await Reconnect();
            menu.Items.Add(reconnect);
            var choose = new MenuItem { Header = "Choose connection…" };
            choose.Click += async (_, _) => await ChooseSshProfileForPaneAsync(tab, id, view);
            menu.Items.Add(choose);
            if (view.EndedText is null)
                view.ShowEnded(null, EndedBar(id, view, null, EndedPaneRule.NotConnected, binding.ConnectionDestination));
        }
        else if (binding is not { ProfileId: "generic", AgentProfileId: not null })
        {
            var start = new MenuItem { Header = "Start saved profile" };
            start.Click += async (_, _) => await StartSingleSavedProfileAsync(tab, id);
            menu.Items.Add(start);
        }
        if (binding.AgentProfileId is not null)
        {
            var choose = new MenuItem { Header = "Choose a conversation" };
            choose.Click += async (_, _) => await StartPaneAgentAsync(id, view, binding, AgentStartMode.PickConversation);
            menu.Items.Add(choose);
            var fresh = new MenuItem { Header = "New conversation" };
            fresh.Click += async (_, _) => await StartPaneAgentAsync(id, view, binding, AgentStartMode.New);
            menu.Items.Add(fresh);
        }
        var recoverScreen = new MenuItem { Header = RecoverScreenCommand };
        recoverScreen.Click += async (_, _) => await RecoverScreenAsync(tab);
        menu.Opened += (_, _) => recoverScreen.IsVisible = binding.ConnectionProfileId is null && CanRecoverScreen(tab);
        menu.Items.Add(recoverScreen);
    }

    private async Task ChooseSshProfileForPaneAsync(Guid tab, Guid id, WorkspacePaneView view)
    {
        if (closing || panes.GetValueOrDefault(id) != view) return;
        ConnectionProfile[] profiles;
        try { profiles = await Task.Run(() => ConnectionProfileStore.Open().List().Where(p => p.Protocol == ConnectionProtocol.Ssh).ToArray()); }
        catch (Exception failure) when (IsConnectionCatalogFailure(failure))
        { Notify($"Could not load SSH profiles. {failure.Message}", NoticeSeverity.Failure); return; }
        if (profiles.Length == 0) { Notify("No SSH profiles are available. Create one in Connections first.", NoticeSeverity.Warning); return; }
        var choices = new ComboBox { MinWidth = 360, ItemsSource = profiles.Select(p => $"{p.Name} · {SshDestinationSummary(p)}").ToArray(), SelectedIndex = 0 };
        var dialog = new Window { Title = "Choose SSH connection", Width = 480, Height = 190, CanResize = false,
            Content = new StackPanel { Margin = new Avalonia.Thickness(20), Spacing = 14, Children =
            {
                new TextBlock { Text = "Reconnect this pane using:" }, choices,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8,
                    Children = { ActionButton("Cancel"), ActionButton("Reconnect", WorkspaceButtonVariant.Primary) } }
            }} };
        var buttons = ((StackPanel)((StackPanel)dialog.Content!).Children[2]).Children;
        var cancel = (Button)buttons[0];
        var apply = (Button)buttons[1];
        cancel.IsCancel = apply.IsDefault = true;
        cancel.Click += (_, _) => CloseAlDialog(dialog, false);
        apply.Click += (_, _) => CloseAlDialog(dialog, choices.SelectedIndex >= 0);
        var selected = await ShowAlDialogAsync<bool>(dialog, () => choices.Focus());
        if (!selected || closing || panes.GetValueOrDefault(id) != view || choices.SelectedIndex < 0 || choices.SelectedIndex >= profiles.Length) return;
        await ReconnectSavedSshAsync(tab, id, view, profiles[choices.SelectedIndex]);
    }

    private async Task ReconnectSavedSshAsync(Guid tab, Guid id, WorkspacePaneView view, ConnectionProfile? chosen = null)
    {
        if (closing || panes.GetValueOrDefault(id) != view ||
            restoredPaneBindings.GetValueOrDefault(id) is not { } saved) return;
        var profileId = saved.ConnectionProfileId;
        ConnectionProfile? profile = chosen;
        if (profile is null && profileId is Guid expectedId)
        try { profile = await Task.Run(() => ConnectionProfileStore.Open().List().FirstOrDefault(item => item.Id == expectedId)); }
        catch (Exception failure) when (IsConnectionCatalogFailure(failure))
        {
            Notify($"Could not load the saved SSH profile. {failure.Message}", NoticeSeverity.Failure);
            return;
        }
        if (closing || panes.GetValueOrDefault(id) != view || restoredPaneBindings.GetValueOrDefault(id) != saved) return;
        if (profile is not { Protocol: ConnectionProtocol.Ssh } || !profile.IsValid())
        {
            Notify("The SSH profile is unavailable. Choose a connection for this pane or remove it.", NoticeSeverity.Warning);
            return;
        }
        var destination = SshDestinationSummary(profile);
        if (!string.Equals(destination, saved.ConnectionDestination, StringComparison.Ordinal) &&
            !await ConfirmAsync("Review SSH destination", $"This profile now targets {destination}. Reconnect this pane to that destination?",
                "Reconnect", ConfirmationKind.Neutral)) return;
        if (closing || panes.GetValueOrDefault(id) != view || restoredPaneBindings.GetValueOrDefault(id) != saved) return;
        await ReconnectSshPaneAsync(tab, id, profile);
        if (panes.GetValueOrDefault(id) != view && panes.ContainsKey(id))
        {
            restoredPaneBindings[id] = saved with { ConnectionProfileId = profile.Id, ConnectionDestination = destination };
            MarkMainSnapshotDirty();
        }
    }

    private async Task RecoverUnavailablePaneAsync(Guid tab, Guid id, Guid session, PendingRestoredPane pending)
    {
        if (closing || panes.GetValueOrDefault(id) != pending.View || !layouts.TryGetValue(tab, out var layout) ||
            !layout.TryUnbind(id, session, out var next))
            throw new InvalidOperationException("The saved pane changed during restore.");
        var binding = pending.Binding;
        var leaf = new WorkspacePane(id, null);
        var placeholder = new WorkspacePaneView(leaf, ActivateWorkspacePane, committedTheme);
        placeholder.SetFontSize(pending.View.Terminal.TerminalFontSize, pending.View.FontSizeOverride.HasValue);
        var owner = pending.View.Controller.Generation;
        if (owner == Guid.Empty) owner = controller.Generation;
        var state = owner != Guid.Empty && binding.Session is { } link && owner != link.OwnerGeneration
            ? WorkspaceRestoreStatus.OwnerChanged : WorkspaceRestoreStatus.Unknown;
        placeholder.SetPlaceholder(ShellName(binding.ProfileId), state);
        ConfigurePaneMenu(leaf, placeholder);
        AddRecoveryActions(tab, id, placeholder, binding);
        ReplaceRecoveredPane(tab, id, next, pending.View, placeholder);
        await pending.View.DisposeAsync();
        // A terminal that ended while no window showed it says how.
        if (binding.Session is { } ended && owner == ended.OwnerGeneration)
            await ShowEarlyEndAsync(tab, id, ended.SessionId, owner, closesByRule: false);
    }

    private async Task RetryObserverAsync(Guid tab, Guid id, WorkspacePaneView placeholder, WorkspaceSessionLink link)
    {
        if (splitting || importingScreen || restoringMainSnapshot || closing ||
            panes.GetValueOrDefault(id) != placeholder || restoredPaneBindings.GetValueOrDefault(id)?.Session != link) return;
        splitting = true;
        var leaf = new WorkspacePane(id, link.SessionId);
        WorkspacePaneView? attempt = new(leaf, ActivateWorkspacePane, committedTheme)
            { ExpectedGeneration = link.OwnerGeneration };
        try
        {
            await attempt.ConnectAsync();
            if (closing || panes.GetValueOrDefault(id) != placeholder ||
                restoredPaneBindings.GetValueOrDefault(id) is not { } binding || binding.Session != link) return;
            var owner = attempt.Controller.Generation;
            if (owner != Guid.Empty && owner != link.OwnerGeneration)
            {
                placeholder.SetPlaceholder(ShellName(binding.ProfileId), WorkspaceRestoreStatus.OwnerChanged);
                Notify(WorkspaceStyle.RestoreOwnerChangedDetail, NoticeSeverity.Warning);
                return;
            }
            if (attempt.Controller.Generation != link.OwnerGeneration ||
                attempt.Controller.Current is not { Exited: false, CanWrite: false } current || current.Id != link.SessionId ||
                !layouts.TryGetValue(tab, out var layout) || !layout.TryBind(id, link.SessionId, out var next))
            {
                Notify("The saved terminal is unavailable. No new shell was started.", NoticeSeverity.Warning);
                return;
            }
            await attempt.Controller.ClaimIfFreeAsync();
            if (closing || panes.GetValueOrDefault(id) != placeholder || layouts.GetValueOrDefault(tab) != layout ||
                restoredPaneBindings.GetValueOrDefault(id) != binding || attempt.Controller.Generation != link.OwnerGeneration ||
                attempt.Controller.Current is not { Exited: false } live || live.Id != link.SessionId) return;
            attempt.SetFontSize(placeholder.Terminal.TerminalFontSize, placeholder.FontSizeOverride.HasValue);
            ConfigurePaneMenu(leaf, attempt);
            ReplaceRecoveredPane(tab, id, next, placeholder, attempt);
            attempt = null;
            await placeholder.DisposeAsync();
            MarkMainSnapshotDirty();
        }
        finally
        {
            splitting = false;
            if (attempt is not null) await attempt.DisposeAsync();
        }
    }

    private Task<WorkspaceLayout?> StartRestoredMainProfileAsync(Guid tabId, Guid paneId, Func<bool>? stillConfirmed = null, string folder = "",
        Action<string>? refused = null) =>
        StartInRestoredPaneAsync(tabId, paneId, (saved, generation, current) =>
            SavedProfileLauncher.StartAsync(saved, folder, preferredDomain, generation,
                () => current() && stillConfirmed?.Invoke() != false, profileRecovery, message =>
                {
                    Notify(message, NoticeSeverity.Warning);
                    refused?.Invoke(message);
                }, ReportFromTerminal, NewRecoveryController, starter: Shells));

    /// <summary>Prepares each connection that a restored pane opens. Checks replace it.</summary>
    internal Action<SessionController>? RecoveryConnecting { get; set; }

    private SessionController NewRecoveryController()
    {
        var created = new SessionController();
        RecoveryConnecting?.Invoke(created);
        return created;
    }

    /// <summary>Starts a terminal and shows it in the empty saved pane. The start returns null when it started nothing.</summary>
    private async Task<WorkspaceLayout?> StartInRestoredPaneAsync(Guid tabId, Guid paneId,
        Func<WorkspacePaneSnapshot, Guid, Func<bool>, Task<WorkspaceSessionLink?>> start)
    {
        if (closing || splitting || restoringMainSnapshot || importingScreen || !restoredPaneBindings.TryGetValue(paneId, out var saved) ||
            !layouts.TryGetValue(tabId, out var layout) || !layout.Panes.Any(leaf => leaf.PaneId == paneId && leaf.SessionId is null))
            return null;
        var generation = controller.Generation;
        bool IsCurrent() => !closing && controller.Generation == generation && controller.Connected &&
            layouts.GetValueOrDefault(tabId) == layout && restoredPaneBindings.GetValueOrDefault(paneId) == saved;
        splitting = true;
        WorkspacePaneView? pending = null;
        try
        {
            var created = await start(saved, generation, IsCurrent);
            if (created is null) return null;
            if (!IsCurrent())
            {
                if (!closing) Notify("The saved pane changed. The new terminal remains available in Explorer.", NoticeSeverity.Warning);
                return null;
            }
            var leaf = new WorkspacePane(paneId, created.SessionId);
            pending = new WorkspacePaneView(leaf, ActivateWorkspacePane, committedTheme)
            {
                ExpectedGeneration = created.OwnerGeneration
            };
            RecoveryConnecting?.Invoke(pending.Controller);
            await pending.ConnectAsync();
            // A program can end at any moment of its start. The pane then says how.
            async Task<bool> EndedAlreadyAsync() => pending!.Controller.Current is not { Exited: false } && IsCurrent() &&
                await ShowEarlyEndAsync(tabId, paneId, created.SessionId, generation);
            if (await EndedAlreadyAsync()) return layouts.GetValueOrDefault(tabId);
            if (!IsCurrent() || pending.Controller.Generation != generation ||
                pending.Controller.Current is not { Exited: false, CanWrite: false } observed || observed.Id != created.SessionId ||
                !layout.TryBind(paneId, created.SessionId, out var next))
            {
                if (!closing) Notify("The saved pane changed. The new terminal remains available in Explorer.", NoticeSeverity.Warning);
                return null;
            }
            if (!panes.TryGetValue(paneId, out var old)) return null;
            await pending.Controller.ClaimIfFreeAsync();
            if (panes.GetValueOrDefault(paneId) == old && await EndedAlreadyAsync()) return layouts.GetValueOrDefault(tabId);
            if (!IsCurrent() || panes.GetValueOrDefault(paneId) != old ||
                pending.Controller.Generation != generation || pending.Controller.Current is not { Exited: false } live ||
                live.Id != created.SessionId) return null;
            pending.SetFontSize(old.Terminal.TerminalFontSize, old.FontSizeOverride.HasValue);
            ConfigurePaneMenu(leaf, pending);
            restoredPaneBindings.Remove(paneId);
            ReplaceRecoveredPane(tabId, paneId, next, old, pending);
            pending = null;
            await old.DisposeAsync();
            MarkMainSnapshotDirty();
            return next;
        }
        finally
        {
            splitting = false;
            if (pending is not null) await pending.DisposeAsync();
        }
    }

    private void ReplaceRecoveredPane(Guid tab, Guid id, WorkspaceLayout next, WorkspacePaneView old, WorkspacePaneView view)
    {
        var hadFocus = old.Terminal.IsFocused;
        old.Controller.Changed -= RefreshActivePane;
        panes[id] = view;
        view.Controller.Changed += RefreshActivePane;
        layouts[tab] = next;
        if (displayedTab == tab) ShowPaneLayout(next);
        else screenViews.GetValueOrDefault(tab)?.ShowLayout(next);
        if (hadFocus && displayedTab == tab && next.ActivePaneId == id) view.FocusTerminal();
    }
}
