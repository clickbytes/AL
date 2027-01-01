using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The selected session: its name and actions, its screens, then the sections that are passed in.</summary>
internal sealed class SessionDetailView : StackPanel
{
    private const string InvalidName = "Use 1 to 80 characters without control characters.";
    private readonly TextBlock heading = new() { Name = "SessionHeading", TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBox name = new() { Name = "FullSessionName", IsVisible = false, MinWidth = 220 };
    private readonly Button open;
    private readonly Button rename;
    private readonly Button delete;
    private readonly TextBlock deleteReason;
    private readonly TextBlock nameReason;
    private readonly TextBlock status;
    private readonly StackPanel screens = new() { Spacing = 4 };
    private readonly IReadOnlyList<ISessionSection> sections;
    private readonly AgentPaneTitle titles;
    private readonly IBrush text;
    private readonly IBrush muted;
    private SessionDetail? shown;
    private bool busy;

    internal Func<Guid, Task<string>>? Open { get; set; }
    internal Func<Guid, Task<string>>? Delete { get; set; }
    internal Func<Guid, string, Task<string>>? Rename { get; set; }

    internal SessionDetailView(AgentPaneTitle titles, IBrush text, IBrush muted, IBrush accent, IBrush border,
        params ISessionSection[] sections)
    {
        this.titles = titles;
        this.text = text;
        this.muted = muted;
        this.sections = sections;
        Spacing = 8;
        heading.Foreground = text;
        heading.FontSize = WorkspaceStyle.FontSize + 4;
        heading.FontWeight = FontWeight.SemiBold;
        heading.VerticalAlignment = VerticalAlignment.Center;
        name.Foreground = text;
        name.BorderBrush = border;
        AutomationProperties.SetName(name, "Session name");
        name.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Escape && TryCancelRename()) e.Handled = true;
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            await SubmitNameAsync();
        };
        open = WorkspaceButtonStyle.CreateOutline("Open", accent, accent, "ResumeFullSession");
        rename = WorkspaceButtonStyle.CreateOutline("Rename", text, border, "RenameFullSession");
        delete = WorkspaceButtonStyle.CreateOutline("Delete", text, border, "DeleteSavedSession");
        WorkspaceButtonStyle.SetIcon(open, WorkspaceIcon.Resume);
        WorkspaceButtonStyle.SetIcon(rename, WorkspaceIcon.Rename);
        WorkspaceButtonStyle.SetIcon(delete, WorkspaceIcon.Trash);
        OperationButtonState.ReserveWidth(open, "Opening session…");
        OperationButtonState.ReserveWidth(rename, "Saving…");
        OperationButtonState.ReserveWidth(delete, "Deleting…");
        open.Click += async (_, _) => await RunAsync(Open, open, "Opening session…");
        delete.Click += async (_, _) => await RunAsync(Delete, delete, "Deleting…");
        rename.Click += (_, _) => StartRename();
        deleteReason = Note("Close this session to delete it.");
        deleteReason.Name = "DeleteSessionReason";
        nameReason = Note(InvalidName);
        status = Note("");
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(nameReason, AutomationLiveSetting.Polite);
        Children.Add(new WrapPanel { ItemSpacing = 8, LineSpacing = 4, Children = { heading, name, open, rename, delete } });
        Children.Add(nameReason);
        Children.Add(deleteReason);
        Children.Add(status);
        Children.Add(WorkspaceStyle.SectionHeading("Screens and terminals", accent));
        Children.Add(screens);
        foreach (var section in sections) Children.Add(section.View);
        Show(null);
    }

    /// <summary>A line about the whole page, such as why the sessions cannot be read.</summary>
    internal void Report(string message)
    {
        status.Text = message;
        status.IsVisible = message.Length > 0;
    }

    internal void Show(SessionDetail? detail)
    {
        var same = detail is not null && detail.Summary.Id == shown?.Summary.Id;
        shown = detail;
        if (!same)
        {
            TryCancelRename();
            Report("");
        }
        foreach (var child in Children) child.IsVisible = detail is not null;
        name.IsVisible = same && name.IsVisible;
        heading.IsVisible = detail is not null && !name.IsVisible;
        nameReason.IsVisible = name.IsVisible && !ValidName(name.Text);
        status.IsVisible = !string.IsNullOrEmpty(status.Text);
        deleteReason.IsVisible = detail is { HasWindow: true };
        heading.Text = detail?.Summary.Name ?? "";
        ShowScreens(detail);
        EnableActions();
        foreach (var section in sections) section.Show(detail);
    }

    internal bool TryCancelRename()
    {
        if (!name.IsVisible) return false;
        name.IsVisible = nameReason.IsVisible = false;
        heading.IsVisible = true;
        rename.Focus();
        return true;
    }

    private void StartRename()
    {
        if (shown is null) return;
        name.Text = shown.Summary.Name;
        heading.IsVisible = false;
        name.IsVisible = true;
        name.Focus();
        name.SelectAll();
    }

    private async Task SubmitNameAsync()
    {
        var value = name.Text?.Trim() ?? "";
        nameReason.IsVisible = !ValidName(value);
        if (nameReason.IsVisible || shown is null) return;
        TryCancelRename();
        if (value != shown.Summary.Name && Rename is { } handler) await RunAsync(id => handler(id, value), rename, "Saving…");
    }

    private async Task RunAsync(Func<Guid, Task<string>>? action, Button button, string pending)
    {
        if (busy || action is null || shown is not { } session) return;
        busy = true;
        EnableActions();
        using var feedback = OperationButtonState.Begin(button, pending);
        try
        {
            var message = await action(session.Summary.Id);
            Report(shown?.Summary.Id == session.Summary.Id || string.IsNullOrEmpty(message)
                ? message : $"{session.Summary.Name} · {message}");
        }
        finally
        {
            busy = false;
            EnableActions();
        }
    }

    private void EnableActions()
    {
        open.IsEnabled = rename.IsEnabled = !busy && shown is not null;
        delete.IsEnabled = !busy && shown is { HasWindow: false };
    }

    private void ShowScreens(SessionDetail? detail)
    {
        screens.Children.Clear();
        if (detail is null) return;
        if (detail.Screens.Count == 0) screens.Children.Add(Note("No screens saved."));
        for (var i = 0; i < detail.Screens.Count; i++)
        {
            var screen = detail.Screens[i];
            var title = WorkspaceStyle.Label(
                WorkspaceMarkerCaption.Format(screen.Name ?? $"Screen {i + 1}", screen.MarkerId), text);
            title.FontWeight = FontWeight.SemiBold;
            screens.Children.Add(title);
            var names = titles.Saved(screen.Panes.Select(pane => pane.Saved));
            foreach (var pane in screen.Panes)
            {
                var line = WorkspaceStyle.Label("    " + string.Join(" · ", new[]
                {
                    names[pane.Id], pane.Folder, Describe(pane.State)
                }.Where(part => part is not null)), muted);
                line.TextWrapping = TextWrapping.Wrap;
                screens.Children.Add(line);
            }
        }
    }

    private static string Describe(SessionPaneState state) => state switch
    {
        SessionPaneState.Running => "Running",
        SessionPaneState.Ended => "Ended",
        SessionPaneState.InBackground => "In background",
        SessionPaneState.Empty => "Empty",
        _ => "State unknown"
    };

    private TextBlock Note(string value)
    {
        var note = WorkspaceStyle.Label(value, muted);
        note.TextWrapping = TextWrapping.Wrap;
        return note;
    }

    private static bool ValidName(string? value) =>
        value?.Trim() is { Length: > 0 and <= WorkspaceSnapshot.MaximumNameLength } clean && !clean.Any(char.IsControl);
}
