using AL.Agents;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace AL.Desktop;

internal enum AgentFormMode { Attach, Create }

/// <summary>The inline form that adds an account. A failed submit keeps everything that was typed.</summary>
internal sealed class AgentAccountFormView : Border
{
    private readonly AgentAccountsPresenter presenter;
    private readonly TextBlock heading;
    private readonly TextBox name = new() { Name = "AgentFormName", Watermark = "For example Work" };
    private readonly ComboBox agent = new() { Name = "AgentFormAgent", MinWidth = 210 };
    private readonly TextBlock folderLabel;
    private readonly TextBox folder = new() { Name = "AgentFormFolder" };
    private readonly TextBlock preview;
    private readonly TextBlock error;
    private readonly Button browse;
    private readonly Button submit;
    private readonly Button cancel;
    private string suggested = "";

    internal AgentFormMode Mode { get; private set; }
    internal Func<AgentDialogs> Dialogs { get; set; } = () => AgentDialogs.Unavailable;
    /// <summary>The form added a profile and closed itself.</summary>
    internal event Action<Guid>? Added;
    internal event Action? Cancelled;

    internal AgentAccountFormView(AgentAccountsPresenter presenter, AgentPageControls controls)
    {
        this.presenter = presenter;
        Name = "AgentAccountForm";
        IsVisible = false;
        BorderBrush = controls.Border;
        BorderThickness = new Thickness(1);
        Padding = new Thickness(10);
        heading = controls.Label("", controls.Text);
        heading.FontWeight = Avalonia.Media.FontWeight.SemiBold;
        folderLabel = controls.Label("", controls.Text);
        preview = controls.Label("", controls.Muted);
        preview.Name = "AgentFormPreview";
        error = controls.Error("AgentFormError");
        agent.ItemsSource = presenter.Catalog.Adapters.Select(adapter => adapter.DisplayName).ToArray();
        agent.SelectedIndex = 0;
        AutomationProperties.SetName(name, "Account name");
        AutomationProperties.SetName(agent, "Agent");
        browse = controls.Button("Browse…", "AgentFormBrowse", BrowseAsync, "Browse for a folder", WorkspaceIcon.FolderOpen);
        submit = controls.Button("Add", "AgentFormSubmit", SubmitAsync, main: true);
        cancel = controls.Button("Cancel", "AgentFormCancel", () => { Cancel(); return Task.CompletedTask; });
        browse.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(browse, Dock.Right);
        var folderRow = new DockPanel { Children = { browse, folder } };
        var actions = new WrapPanel { Orientation = Orientation.Horizontal, LineSpacing = 4, Children = { submit, cancel } };
        Child = new StackPanel
        {
            Spacing = 6,
            Children = { heading, controls.Label("Name", controls.Text), name, controls.Label("Agent", controls.Text), agent,
                folderLabel, folderRow, preview, actions, error }
        };
        name.TextChanged += (_, _) => UpdatePreview();
        folder.TextChanged += (_, _) => UpdatePreview();
        agent.SelectionChanged += (_, _) => SuggestParent();
        name.KeyDown += SubmitOnEnter;
        folder.KeyDown += SubmitOnEnter;
    }

    internal void Open(AgentFormMode mode)
    {
        Mode = mode;
        var create = mode == AgentFormMode.Create;
        heading.Text = create ? "New account" : "Use another folder";
        folderLabel.Text = create ? "Parent folder" : "Account folder";
        AutomationProperties.SetName(folder, folderLabel.Text);
        submit.Content = create ? "Create" : "Add";
        WorkspaceButtonStyle.SetIcon(submit, WorkspaceIcon.Plus);
        AutomationProperties.SetName(submit, create ? "Create account" : "Add account folder");
        browse.IsVisible = Dialogs().PickFolder is not null;
        AgentPageControls.Show(error, null);
        SuggestParent();
        UpdatePreview();
        IsVisible = true;
        name.Focus();
    }

    internal void Cancel()
    {
        Reset();
        Cancelled?.Invoke();
    }

    internal void ClearError() => AgentPageControls.Show(error, null);

    internal void SetEnabled(bool enabled) => submit.IsEnabled = browse.IsEnabled = enabled;

    private void Reset()
    {
        IsVisible = false;
        name.Text = folder.Text = suggested = "";
        agent.SelectedIndex = 0;
        AgentPageControls.Show(error, null);
    }

    // Replaces only an empty field or an earlier suggestion, never what was typed or picked.
    private void SuggestParent()
    {
        if (agent.SelectedIndex < 0 || !string.IsNullOrEmpty(folder.Text) && folder.Text != suggested) return;
        folder.Text = suggested = Mode == AgentFormMode.Create
            ? AgentAccountFinder.ForCurrentUser().NewAccountParent(presenter.Catalog.Adapters[agent.SelectedIndex]) : "";
    }

    private void UpdatePreview()
    {
        var valid = NewAccountFolder.TryBuild(folder.Text ?? "", name.Text ?? "", out var path, out _);
        AgentPageControls.Show(preview, Mode == AgentFormMode.Create && valid ? "Folder to create: " + path : null);
    }

    private async Task BrowseAsync()
    {
        if (Dialogs().PickFolder is not { } pick) return;
        var chosen = await pick(Mode == AgentFormMode.Create ? "Choose a parent folder" : "Choose an account folder");
        if (chosen is not null) folder.Text = chosen;
        browse.Focus();
    }

    private void SubmitOnEnter(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || !submit.IsEnabled) return;
        e.Handled = true;
        _ = UiCommand.RunAsync(SubmitAsync, "Manage agent accounts");
    }

    private async Task SubmitAsync()
    {
        if (agent.SelectedIndex < 0 || !presenter.CanAct) return;
        var adapterId = presenter.Catalog.Adapters[agent.SelectedIndex].Id;
        AgentPageControls.Show(error, null);
        var outcome = Mode == AgentFormMode.Create
            ? await presenter.CreateAsync(name.Text ?? "", adapterId, folder.Text ?? "")
            : await presenter.AttachAsync(name.Text ?? "", adapterId, folder.Text ?? "");
        if (outcome is null) return;
        if (outcome.Succeeded)
        {
            Reset();
            Added?.Invoke(outcome.ProfileId);
            return;
        }
        AgentPageControls.Show(error, outcome.Error);
        submit.Focus();
    }
}
