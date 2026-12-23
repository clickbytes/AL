using AL.Agents;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>One account with its sign-in state and its sign-in, rename and detach actions.</summary>
internal sealed class AgentAccountRowView : Border
{
    private readonly AgentAccountsPresenter presenter;
    private readonly TextBlock title;
    private readonly TextBlock description;
    private readonly TextBlock folder;
    private readonly TextBlock signIn;
    private readonly Border mark = new()
    {
        Width = WorkspaceStyle.IconSize, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Top
    };
    private readonly AgentPageControls controls;
    private readonly TextBlock warning;
    private readonly TextBlock error;
    private readonly TextBox input = new();
    private readonly Button start;
    private readonly Button check;
    private bool signingIn;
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
        this.controls = controls;
        Row = row;
        var id = row.Profile.Id.ToString("N");
        Name = "AgentRow_" + id;
        BorderBrush = controls.Border;
        BorderThickness = new Thickness(1);
        Padding = new Thickness(10, 8);
        title = controls.Label("", controls.Text);
        title.FontWeight = FontWeight.SemiBold;
        description = controls.Label("", controls.Muted);
        folder = controls.Label("", controls.Muted);
        signIn = controls.Label("", controls.Text);
        signIn.Name = "AgentSignInState_" + id;
        AutomationProperties.SetLiveSetting(signIn, AutomationLiveSetting.Polite);
        warning = controls.Label("", controls.Warning);
        warning.Name = "AgentSignInWarning_" + id;
        AutomationProperties.SetLiveSetting(warning, AutomationLiveSetting.Polite);
        error = controls.Error("AgentRowError_" + id);
        start = controls.Button("Sign in", "AgentSignIn_" + id, SignInAsync, icon: WorkspaceIcon.Plug);
        check = controls.Button("Check", "AgentCheck_" + id, () => { presenter.SignIns.Check(Row); return Task.CompletedTask; },
            icon: WorkspaceIcon.Refresh);
        rename = controls.Button("Rename", "AgentRename_" + id, () => { StartRename(); return Task.CompletedTask; },
            icon: WorkspaceIcon.Rename);
        detach = controls.Button("Detach", "AgentDetach_" + id, DetachAsync, icon: WorkspaceIcon.Detach);
        actions = new WrapPanel { Orientation = Orientation.Horizontal, LineSpacing = 4, Children = { start, check, rename, detach } };
        input.Name = "AgentRenameInput_" + id;
        input.KeyDown += OnInputKeyDown;
        save = controls.Button("Save name", "AgentRenameSave_" + id, SaveAsync, icon: WorkspaceIcon.Save);
        var cancel = controls.Button("Cancel", "AgentRenameCancel_" + id, () => { CancelRename(); return Task.CompletedTask; },
            "Cancel rename");
        editor = new StackPanel
        {
            Spacing = 6, IsVisible = false,
            Children = { input, new WrapPanel { LineSpacing = 4, Children = { save, cancel } } }
        };
        Grid.SetColumn(signIn, 1);
        var state = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { mark, signIn } };
        Child = new StackPanel { Spacing = 4, Children = { title, description, folder, state, warning, editor, actions, error } };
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
        AutomationProperties.SetName(check, "Check sign-in of " + name);
        AutomationProperties.SetName(rename, "Rename " + name);
        AutomationProperties.SetName(detach, "Detach " + name);
        AutomationProperties.SetName(input, "New name for " + name);
        rename.IsEnabled = detach.IsEnabled = save.IsEnabled = presenter.CanAct;
        start.IsEnabled = check.IsEnabled = presenter.CanAct && row.State == AgentAccountState.Ready;
        ShowSignIn();
    }

    internal void ShowSignIn()
    {
        var state = presenter.SignIns.Of(Row.Profile.Id);
        signIn.Text = state.Text;
        ShowMark(state);
        var again = !state.Checking && state.State == AgentSignInState.SignedIn ? "Sign in again" : "Sign in";
        if (start.Content is WorkspaceButtonStyle.GlyphLabel caption) caption.Label.Text = again;
        AutomationProperties.SetName(start, $"{again} {Row.Profile.Name}");
        AgentPageControls.Show(warning, state.Warning);
        AutomationProperties.SetName(this,
            string.Join(", ", new[] { Row.Profile.Name, description.Text, Row.Folder, state.Text, state.Warning }
                .Where(part => !string.IsNullOrEmpty(part))));
    }

    // Signed in, signed out and unknown differ in shape and in words, not only in colour.
    private void ShowMark(AgentSignIn state)
    {
        var (shape, color) = state.Checking ? (WorkspaceStyle.Icon(WorkspaceIcon.AgentWorking), controls.Muted)
            : state.State switch
            {
                AgentSignInState.SignedIn => (WorkspaceStyle.Icon(WorkspaceIcon.AgentDone), controls.Text),
                AgentSignInState.SignedOut => (WorkspaceStyle.Icon(WorkspaceIcon.Close), (IBrush)controls.Warning),
                _ => (new TextBlock
                {
                    Text = "?", FontSize = WorkspaceStyle.FontSize, FontWeight = FontWeight.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center
                }, controls.Muted)
            };
        mark.Child = shape;
        mark.SetValue(TextElement.ForegroundProperty, color);
        signIn.Foreground = color;
    }

    private async Task SignInAsync()
    {
        // A second press must not start a second terminal while the first is being asked for or started.
        if (signingIn) return;
        signingIn = true;
        try
        {
            var row = Row;
            var dialogs = Dialogs();
            AgentPageControls.Show(error, null);
            if (dialogs.SignIn is null)
            {
                AgentPageControls.Show(error, "Signing in is not available here.");
                return;
            }
            // A running check may still find a stored login.
            var known = presenter.SignIns.Of(row.Profile.Id);
            if ((known.Checking || known.State == AgentSignInState.SignedIn) &&
                !(dialogs.ConfirmSignIn is { } confirm && await confirm("Sign in again?", known.Checking
                    ? $"The sign-in of {row.Profile.Name} is still being checked. If it is signed in, signing in again replaces the stored login."
                    : $"{row.Profile.Name} is already signed in. Signing in again replaces the stored login."))) return;
            // The account can be renamed, detached or reloaded while the question is open.
            if (presenter.Rows.All(listed => listed.Profile != row.Profile)) return;
            if (await dialogs.SignIn(row.Profile.Id)) presenter.SignIns.SignInStarted(Row);
        }
        finally { signingIn = false; }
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
