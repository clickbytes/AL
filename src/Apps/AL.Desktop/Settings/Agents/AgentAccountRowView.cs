using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace AL.Desktop;

/// <summary>One account with its rename and detach actions.</summary>
internal sealed class AgentAccountRowView : Border
{
    private readonly AgentAccountsPresenter presenter;
    private readonly TextBlock title;
    private readonly TextBlock description;
    private readonly TextBlock folder;
    private readonly TextBlock error;
    private readonly TextBox input = new();
    private readonly Button rename;
    private readonly Button detach;
    private readonly Button save;
    private readonly WrapPanel actions;
    private readonly StackPanel editor;

    internal AgentAccountRow Row { get; private set; }
    internal bool IsRenaming => editor.IsVisible;
    internal Func<AgentDialogs> Dialogs { get; set; } = () => AgentDialogs.Unavailable;
    internal event Action<int>? Detached;
    internal Func<int> Position { get; set; } = () => 0;

    internal AgentAccountRowView(AgentAccountsPresenter presenter, AgentPageControls controls, AgentAccountRow row)
    {
        this.presenter = presenter;
        Row = row;
        var id = row.Profile.Id.ToString("N");
        Name = "AgentRow_" + id;
        BorderBrush = controls.Border;
        BorderThickness = new Thickness(1);
        Padding = new Thickness(10, 8);
        title = controls.Label("", controls.Text);
        title.FontWeight = Avalonia.Media.FontWeight.SemiBold;
        description = controls.Label("", controls.Muted);
        folder = controls.Label("", controls.Muted);
        error = controls.Error("AgentRowError_" + id);
        rename = controls.Button("Rename", "AgentRename_" + id, () => { StartRename(); return Task.CompletedTask; });
        detach = controls.Button("Detach", "AgentDetach_" + id, DetachAsync);
        actions = new WrapPanel { Orientation = Orientation.Horizontal, LineSpacing = 4, Children = { rename, detach } };
        input.Name = "AgentRenameInput_" + id;
        input.KeyDown += OnInputKeyDown;
        save = controls.Button("Save name", "AgentRenameSave_" + id, SaveAsync);
        var cancel = controls.Button("Cancel", "AgentRenameCancel_" + id, () => { CancelRename(); return Task.CompletedTask; },
            "Cancel rename");
        editor = new StackPanel
        {
            Spacing = 6, IsVisible = false,
            Children = { input, new WrapPanel { LineSpacing = 4, Children = { save, cancel } } }
        };
        Child = new StackPanel { Spacing = 4, Children = { title, description, folder, editor, actions, error } };
        Update(row);
    }

    internal void Update(AgentAccountRow row)
    {
        Row = row;
        var name = row.Profile.Name;
        title.Text = name;
        var state = row.State switch
        {
            AgentAccountState.FolderMissing => "Folder missing or unavailable",
            AgentAccountState.UnknownAgent => "Agent not supported by this version",
            _ => null
        };
        description.Text = state is null ? row.AgentName : $"{row.AgentName} · {state}";
        folder.Text = row.Folder;
        ToolTip.SetTip(folder, row.Folder);
        AutomationProperties.SetName(this, $"{name}, {description.Text}, {row.Folder}");
        AutomationProperties.SetName(rename, "Rename " + name);
        AutomationProperties.SetName(detach, "Detach " + name);
        AutomationProperties.SetName(input, "New name for " + name);
        rename.IsEnabled = detach.IsEnabled = save.IsEnabled = presenter.CanAct;
    }

    internal void FocusActions() => rename.Focus();

    internal void ClearError() => AgentPageControls.Show(error, null);

    internal void CancelRename()
    {
        editor.IsVisible = false;
        actions.IsVisible = true;
        AgentPageControls.Show(error, null);
        rename.Focus();
    }

    private void StartRename()
    {
        input.Text = Row.Profile.Name;
        AgentPageControls.Show(error, null);
        actions.IsVisible = false;
        editor.IsVisible = true;
        input.Focus();
        input.SelectAll();
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None) return;
        e.Handled = true;
        _ = UiCommand.RunAsync(SaveAsync, "Manage agent accounts");
    }

    private async Task SaveAsync()
    {
        if (!presenter.CanAct) return;
        AgentPageControls.Show(error, null);
        var outcome = await presenter.RenameAsync(Row.Profile, input.Text ?? "");
        if (outcome is null) return;
        if (outcome.Succeeded) CancelRename();
        else
        {
            AgentPageControls.Show(error, outcome.Error);
            save.Focus();
        }
    }

    private async Task DetachAsync()
    {
        var profile = Row.Profile;
        AgentPageControls.Show(error, null);
        if (!await Dialogs().ConfirmDetach("Detach account?",
            $"AL forgets {profile.Name}. The folder {Row.Folder} and its sign-in stay on disk.")) return;
        var position = Position();
        var outcome = await presenter.DetachAsync(profile);
        if (outcome is null) return;
        if (outcome.Succeeded) Detached?.Invoke(position);
        else
        {
            AgentPageControls.Show(error, outcome.Error);
            detach.Focus();
        }
    }
}
