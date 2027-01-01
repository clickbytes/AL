using AL.Agents;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>One account with its state, the one action that fits it, and a menu with the others.</summary>
internal sealed class AgentAccountRowView : Border
{
    private readonly AgentAccountsPresenter presenter;
    private readonly TextBlock title;
    private readonly TextBlock description;
    private readonly TextBlock folder;
    private readonly TextBlock state;
    private readonly BusyIndicator activity;
    private readonly Button retry;
    private BusyIndicator.Operation? manualCheck;
    private readonly TextBlock reason;
    private readonly Border mark = new()
    {
        Width = WorkspaceStyle.IconSize, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Top
    };
    private readonly AgentPageControls controls;
    private readonly TextBlock warning;
    private readonly TextBlock details;
    private readonly Button showDetails;
    private readonly Grid warningLine;
    private readonly TextBlock error;
    private readonly TextBox input = new();
    private readonly Button main;
    private readonly Button more;
    private readonly Button save;
    private readonly WrapPanel actions;
    private readonly StackPanel editor;
    private bool acting;
    // The account as it was when the name editor opened, so that a change made elsewhere meanwhile is not overwritten.
    private AgentProfile renamed;

    internal AgentAccountRow Row { get; private set; }
    internal AgentAccountStatus Status => AgentAccountStatus.Of(Row.State, presenter.SignIns.Of(Row.Profile.Id));
    internal bool IsRenaming => editor.IsVisible;
    internal Func<AgentDialogs> Dialogs { get; set; } = () => AgentDialogs.Unavailable;
    internal event Action<int>? Removed;
    internal event Action? Moved;
    internal Func<int> Position { get; set; } = () => 0;

    internal AgentAccountRowView(AgentAccountsPresenter presenter, AgentPageControls controls, AgentAccountRow row)
    {
        this.presenter = presenter;
        this.controls = controls;
        Row = row;
        renamed = row.Profile;
        var id = row.Profile.Id.ToString("N");
        Name = "AgentRow_" + id;
        BorderBrush = controls.Border;
        BorderThickness = new Thickness(1);
        Padding = new Thickness(10, 8);
        title = controls.Label("", controls.Text);
        title.FontWeight = FontWeight.SemiBold;
        description = controls.Label("", controls.Muted);
        description.Name = "AgentDescription_" + id;
        folder = controls.Label("", controls.Muted);
        state = controls.Label("", controls.Text);
        state.Name = "AgentSignInState_" + id;
        AutomationProperties.SetLiveSetting(state, AutomationLiveSetting.Polite);
        activity = new BusyIndicator(controls.Accent, state) { Name = "AgentActivity_" + id };
        reason = controls.Label("", controls.Muted);
        reason.Name = "AgentSignInReason_" + id;
        warning = controls.Label("", controls.Warning);
        warning.Name = "AgentSignInWarning_" + id;
        warning.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(warning, AutomationLiveSetting.Polite);
        details = controls.Label("", controls.Warning);
        details.Name = "AgentSignInDetails_" + id;
        details.IsVisible = false;
        showDetails = controls.Button("Details", "AgentDetails_" + id, () =>
        {
            details.IsVisible = !details.IsVisible;
            NameDetailsButton();
            return Task.CompletedTask;
        });
        showDetails.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(showDetails, 1);
        warningLine = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { warning, showDetails } };
        error = controls.Error("AgentRowError_" + id);
        main = controls.Button("Start", "AgentMain_" + id, RunMainAsync, icon: WorkspaceIcon.Play, main: true);
        more = controls.Button("More", "AgentMore_" + id, () => { ShowMenu(); return Task.CompletedTask; });
        retry = controls.Button("Check again", "AgentRetry_" + id, CheckAgainAsync, icon: WorkspaceIcon.Refresh);
        actions = new WrapPanel { Orientation = Orientation.Horizontal, LineSpacing = 4, Children = { main, more, retry } };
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
        Grid.SetColumn(activity, 1);
        var stateLine = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { mark, activity } };
        Child = new StackPanel
        {
            Spacing = 4,
            Children = { title, description, folder, stateLine, reason, warningLine, details, editor, actions, error }
        };
        Update(row);
    }

    internal void Update(AgentAccountRow row)
    {
        Row = row;
        var name = row.Profile.Name;
        title.Text = name;
        description.Text = presenter.OrderOf(row.Profile).IsDefault
            ? $"{row.AgentName} · Default for {row.AgentName}" : row.AgentName;
        folder.Text = row.Folder;
        ToolTip.SetTip(folder, row.Folder);
        AutomationProperties.SetName(more, "More actions for " + name);
        AutomationProperties.SetName(input, "New name for " + name);
        save.IsEnabled = presenter.CanAct;
        ShowSignIn();
    }

    internal void ShowSignIn()
    {
        var signIn = presenter.SignIns.Of(Row.Profile.Id);
        var status = Status;
        if (!signIn.Checking)
        {
            manualCheck?.Dispose();
            manualCheck = null;
        }
        retry.IsVisible = status.Condition == AgentAccountCondition.NotChecked &&
            (signIn.Failure != AgentStatusFailure.None || signIn.Note is AgentSignInNote.Failed or AgentSignInNote.SignInStarted);
        retry.IsEnabled = presenter.CanAct;
        AutomationProperties.SetName(retry, $"Check {Row.Profile.Name} sign-in again");
        state.Text = status.Word;
        AgentPageControls.Show(reason, status.Reason);
        ShowMark(status.Condition);
        ShowMainButton(status.Action);
        var found = signIn.Warning;
        warning.Text = found?.Summary ?? "";
        warningLine.IsVisible = found is not null;
        details.Text = found is null ? "" : string.Join('\n', found.Details);
        if (found is null) details.IsVisible = false;
        NameDetailsButton();
        AutomationProperties.SetName(this,
            string.Join(", ", new[] { Row.Profile.Name, description.Text, Row.Folder, status.Word, status.Reason, found?.Summary }
                .Where(part => !string.IsNullOrEmpty(part))));
    }

    private void NameDetailsButton()
    {
        showDetails.Content = details.IsVisible ? "Hide details" : "Details";
        AutomationProperties.SetName(showDetails,
            $"{(details.IsVisible ? "Hide" : "Show")} details of the warning for {Row.Profile.Name}");
    }

    private void ShowMainButton(AgentAccountAction action)
    {
        // The other actions of an agent that this version does not know, or without its folder, are in the menu.
        main.IsVisible = action != AgentAccountAction.None;
        main.IsEnabled = presenter.CanAct;
        if (action == AgentAccountAction.None) return;
        var (caption, icon) = action switch
        {
            AgentAccountAction.SignIn => ("Sign in", WorkspaceIcon.Plug),
            AgentAccountAction.Approve => ("Approve and check", WorkspaceIcon.Control),
            _ => ("Start", WorkspaceIcon.Play)
        };
        if (main.Content is WorkspaceButtonStyle.GlyphLabel content) content.Label.Text = caption;
        WorkspaceButtonStyle.SetIcon(main, icon);
        AutomationProperties.SetName(main, $"{caption} {Row.Profile.Name}");
    }

    // The states differ in shape and in words, not only in colour.
    private void ShowMark(AgentAccountCondition condition)
    {
        var (shape, color) = condition switch
        {
            AgentAccountCondition.Checking => (WorkspaceStyle.Icon(WorkspaceIcon.AgentWorking), controls.Muted),
            AgentAccountCondition.SignedIn => (WorkspaceStyle.Icon(WorkspaceIcon.AgentDone), controls.Text),
            AgentAccountCondition.NotSignedIn => (WorkspaceStyle.Icon(WorkspaceIcon.Close), (IBrush)controls.Warning),
            AgentAccountCondition.NeedsApproval => (WorkspaceStyle.Icon(WorkspaceIcon.AgentWaiting), controls.Warning),
            AgentAccountCondition.FolderMissing => (WorkspaceStyle.Icon(WorkspaceIcon.AgentFailed), controls.Warning),
            _ => (new TextBlock
            {
                Text = "?", FontSize = WorkspaceStyle.FontSize, FontWeight = FontWeight.Bold,
                HorizontalAlignment = HorizontalAlignment.Center
            }, controls.Muted)
        };
        mark.Child = shape;
        mark.SetValue(TextElement.ForegroundProperty, color);
        state.Foreground = color;
    }

    // A second press must not start a second terminal or open a second question while the first one runs.
    private async Task RunOnceAsync(string pending, Func<AgentDialogs, Task> action)
    {
        if (acting) return;
        using var operation = activity.Begin(pending);
        acting = true;
        try
        {
            AgentPageControls.Show(error, null);
            await action(Dialogs());
        }
        finally { acting = false; }
    }

    private Task RunMainAsync() => Status.Action switch
    {
        AgentAccountAction.SignIn => RunOnceAsync("Opening sign-in…", SignInAsync),
        AgentAccountAction.Approve => RunOnceAsync("Reviewing program…", ApproveAsync),
        AgentAccountAction.Start => RunOnceAsync("Starting agent…", dialogs => StartAsync(dialogs.Start)),
        _ => Task.CompletedTask
    };

    private async Task StartAsync(Func<Guid, Task>? start)
    {
        if (start is null) AgentPageControls.Show(error, "Starting an agent is not available here.");
        else await start(Row.Profile.Id);
    }

    private async Task ApproveAsync(AgentDialogs dialogs)
    {
        if (dialogs.ApproveProgram is null)
        {
            AgentPageControls.Show(error, "Approving a program is not available here.");
            return;
        }
        var adapter = Row.Profile.AdapterId;
        if (!await dialogs.ApproveProgram(adapter)) return;
        presenter.CheckAgain(adapter);
        // After the checks of this page started, so that only the other pages still wait for them.
        dialogs.ProgramApproved?.Invoke(adapter);
    }

    private async Task SignInAsync(AgentDialogs dialogs)
    {
        var row = Row;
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
        // The account can be renamed, removed or reloaded while the question is open.
        if (presenter.Rows.All(listed => listed.Profile != row.Profile)) return;
        if (await dialogs.SignIn(row.Profile.Id)) presenter.SignIns.SignInStarted(Row);
    }

    private Task CheckAgainAsync()
    {
        if (acting || !presenter.CanAct || Row.State != AgentAccountState.Ready) return Task.CompletedTask;
        if (retry.IsFocused) more.Focus();
        manualCheck?.Dispose();
        manualCheck = activity.Begin("Checking sign-in…");
        presenter.SignIns.Check(Row);
        return Task.CompletedTask;
    }

    // Built when it opens, so that it follows the state and the order of that moment.
    private void ShowMenu()
    {
        var order = presenter.OrderOf(Row.Profile);
        var ready = presenter.CanAct && Row.State == AgentAccountState.Ready;
        var signedIn = presenter.SignIns.Of(Row.Profile.Id) is { Checking: false, State: AgentSignInState.SignedIn };
        var menu = new ChromedMenuFlyout();
        Add("StartElsewhere", "Start in another folder…", ready,
            () => RunOnceAsync("Starting agent…", dialogs => StartAsync(dialogs.StartElsewhere)));
        Add("SignIn", signedIn ? "Sign in again" : "Sign in", ready, () => RunOnceAsync("Opening sign-in…", SignInAsync));
        Add("Check", "Check again", ready, CheckAgainAsync);
        Add("OpenFolder", "Open folder", Row.State != AgentAccountState.FolderMissing, () =>
        {
            Dialogs().OpenFolder?.Invoke(Row.Folder);
            return Task.CompletedTask;
        });
        Add("Rename", "Rename", presenter.CanAct, () => { StartRename(); return Task.CompletedTask; });
        Add("MakeDefault", $"Make default for {Row.AgentName}", presenter.CanAct && !order.IsDefault,
            () => MoveAsync(() => presenter.MakeDefaultAsync(Row.Profile)));
        Add("MoveUp", "Move up", presenter.CanAct && !order.IsDefault, () => MoveAsync(() => presenter.MoveAsync(Row.Profile, -1)));
        Add("MoveDown", "Move down", presenter.CanAct && !order.IsLast, () => MoveAsync(() => presenter.MoveAsync(Row.Profile, 1)));
        Add("Remove", "Remove account…", presenter.CanAct, RemoveAsync);
        FlyoutBase.SetAttachedFlyout(more, menu);
        menu.ShowAt(more);

        void Add(string key, string header, bool enabled, Func<Task> action)
        {
            var item = new MenuItem
            {
                Name = "AgentMenu" + key, Header = header, IsEnabled = enabled, FontSize = WorkspaceStyle.FontSize
            };
            AutomationProperties.SetName(item, header.TrimEnd('…'));
            // After the menu has closed: a question then returns the focus to More, and the name editor keeps it.
            item.Click += (_, _) => Dispatcher.UIThread.Post(() =>
            {
                more.Focus();
                _ = UiCommand.RunAsync(action, "Manage agent accounts");
            });
            menu.Items.Add(item);
        }
    }

    internal void FocusActions()
    {
        if (main.IsVisible && main.IsEnabled) main.Focus();
        else more.Focus();
    }

    internal void FocusMore() => more.Focus();

    internal void ClearError() => AgentPageControls.Show(error, null);

    internal void CancelRename()
    {
        editor.IsVisible = false;
        actions.IsVisible = true;
        AgentPageControls.Show(error, null);
        FocusActions();
    }

    private void StartRename()
    {
        renamed = Row.Profile;
        input.Text = renamed.Name;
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
        var outcome = await presenter.RenameAsync(renamed, input.Text ?? "");
        if (outcome is null) return;
        if (outcome.Succeeded) CancelRename();
        else
        {
            AgentPageControls.Show(error, outcome.Error);
            save.Focus();
        }
    }

    private async Task MoveAsync(Func<Task<AgentActionOutcome?>> move)
    {
        AgentPageControls.Show(error, null);
        var outcome = await move();
        if (outcome is null) return;
        if (outcome.Succeeded) Moved?.Invoke();
        else
        {
            AgentPageControls.Show(error, outcome.Error);
            more.Focus();
        }
    }

    private async Task RemoveAsync()
    {
        var profile = Row.Profile;
        AgentPageControls.Show(error, null);
        if (!await Dialogs().ConfirmRemove("Remove account?",
            $"AL forgets {profile.Name}. The folder {Row.Folder} and its sign-in stay on disk.")) return;
        var position = Position();
        var outcome = await presenter.RemoveAsync(profile);
        if (outcome is null) return;
        if (outcome.Succeeded) Removed?.Invoke(position);
        else
        {
            AgentPageControls.Show(error, outcome.Error);
            more.Focus();
        }
    }
}
