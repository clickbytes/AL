using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal enum ReviewPage { Changes, Problems, Context }
internal enum ReviewRequest { NewTask, Folder, Send }

/// <summary>One read-only view over a task. A later selection always supersedes outstanding Git reads.</summary>
internal sealed class TaskReviewDialog
{
    private sealed record Row(string Title, string Detail, ReviewItem? Item = null, ReviewChange? Change = null);

    private readonly IDialogs dialogs;
    private readonly ReviewTasks tasks;
    private readonly Func<Task<ReviewItem[]>> collect;
    private readonly Func<bool> current;
    private readonly Window dialog = new() { Title = "Task review", Width = 1040, SizeToContent = SizeToContent.Height };
    private readonly ListBox list = new() { Name = "ReviewItems" };
    private readonly TextBox filter = new() { Name = "ReviewFilter", Watermark = "Filter items…" };
    private readonly TextBlock project = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock notice = new() { Name = "ReviewNotice", TextWrapping = TextWrapping.Wrap, MaxHeight = 46 };
    private readonly Button folder = Button("Choose folder…");
    private readonly Button refresh = Button("Refresh");
    private readonly Button changes = Button("Changes");
    private readonly Button problems = Button("Problems");
    private readonly Button context = Button("Context");
    private readonly Button add = Button("Add to context");
    private readonly Button send = Button("Review & send…", WorkspaceButtonVariant.Primary);
    private readonly ReviewPreview preview;
    private Row[] rows = [];
    private ReviewStatus? status;
    private ReviewItem? displayed;
    private CancellationTokenSource? loading;
    private CancellationTokenSource? reading;
    private bool closed;
    internal ReviewPage Page { get; private set; }

    internal TaskReviewDialog(IDialogs dialogs, ReviewTasks tasks, Func<Task<ReviewItem[]>> collect, Func<bool> current)
    {
        this.dialogs = dialogs;
        this.tasks = tasks;
        this.collect = collect;
        this.current = current;
        preview = new(dialogs.Theme);
        var colors = new ThemeColors(dialogs.Theme);
        project.Foreground = new SolidColorBrush(colors.Detail);
        notice.Foreground = new SolidColorBrush(colors.Secondary);
        list.ItemTemplate = new FuncDataTemplate<Row>((row, _) => new StackPanel
        {
            Spacing = 2, Margin = new Thickness(4), Children =
            {
                new TextBlock { Text = row?.Title, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = row?.Detail, Foreground = new SolidColorBrush(colors.Secondary),
                    FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis }
            }
        });
        AutomationProperties.SetName(list, "Task items");
        AutomationProperties.SetName(filter, "Filter task items");
        filter.TextChanging += (_, _) => Filter();
        list.SelectionChanged += (_, _) => _ = UiCommand.RunAsync(SelectAsync, "Read task item");
        folder.Click += (_, _) => Finish(ReviewRequest.Folder);
        refresh.Click += (_, _) => Open(Page, true);
        changes.Click += (_, _) => Open(ReviewPage.Changes);
        problems.Click += (_, _) => Open(ReviewPage.Problems);
        context.Click += (_, _) => Open(ReviewPage.Context);
        add.Click += (_, _) => UpdateContext();
        send.Click += (_, _) =>
        {
            if (Page == ReviewPage.Context && list.SelectedItem is Row { Item: null } && tasks.Current.Items.Count > 0)
                Finish(ReviewRequest.Send);
            else Open(ReviewPage.Context);
        };
        dialog.Content = Layout();
    }

    private Control Layout()
    {
        var task = new ComboBox
        {
            Name = "ReviewTask", ItemsSource = tasks.All, SelectedItem = tasks.Current,
            MinWidth = 155, MaxWidth = 265
        };
        AutomationProperties.SetName(task, "Task");
        task.SelectionChanged += (_, _) =>
        {
            if (task.SelectedItem is not ReviewTask next || next == tasks.Current || !KeepCurrent()) return;
            tasks.Choose(next);
            status = null;
            Open(ReviewPage.Changes);
        };
        var create = Button("New task…");
        create.Click += (_, _) => Finish(ReviewRequest.NewTask);
        var close = Button("Close");
        close.IsCancel = true;
        close.Click += (_, _) => dialogs.Close(dialog);
        var left = new DockPanel { Children = { filter, list } };
        DockPanel.SetDock(filter, Dock.Top);
        filter.Margin = new Thickness(0, 0, 0, 6);
        var body = new Grid
        {
            ColumnDefinitions = new("2*,3*"), ColumnSpacing = 10,
            Height = Math.Clamp(dialogs.Area.Height - 310, 170, 520),
            Children = { left, preview }
        };
        Grid.SetColumn(preview, 1);
        return new StackPanel
        {
            Spacing = 9, Margin = new Thickness(16), Children =
            {
                Bar(task, create, folder, refresh), project, Bar(changes, problems, context),
                body, notice, Bar(close, add, send)
            }
        };
    }

    internal async Task<ReviewRequest?> ShowAsync(ReviewPage page, string hint)
    {
        try
        {
            return await dialogs.ShowAsync<ReviewRequest?>(dialog, () =>
            {
                Open(page);
                if (hint.Length > 0) Say(hint);
                filter.Focus();
            }, HandleKey);
        }
        finally
        {
            closed = true;
            reading?.Cancel();
            loading?.Cancel();
        }
    }

    private void HandleKey(KeyEventArgs e)
    {
        if (e.Key == Key.F5 && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            Open(Page, true);
        }
        else if (filter.IsKeyboardFocusWithin && e.Key is Key.Up or Key.Down && list.ItemCount > 0)
        {
            list.SelectedIndex = Math.Clamp(list.SelectedIndex + (e.Key == Key.Up ? -1 : 1), 0, list.ItemCount - 1);
            list.ScrollIntoView(list.SelectedIndex);
            e.Handled = true;
        }
    }

    private void Open(ReviewPage page, bool reload = false)
    {
        if (!KeepCurrent()) return;
        loading?.Cancel();
        reading?.Cancel();
        Page = page;
        filter.Text = "";
        var task = tasks.Current;
        if (page == ReviewPage.Changes && task.Folder is not null && (status is null || reload) ||
            page == ReviewPage.Problems && reload)
        {
            Rows([], "Reading…");
            _ = UiCommand.RunAsync(LoadAsync, "Refresh task review");
            return;
        }
        Render();
    }

    private async Task LoadAsync()
    {
        if (!KeepCurrent()) return;
        var owner = tasks.Current;
        using var request = new CancellationTokenSource();
        loading = request;
        refresh.IsEnabled = false;
        try
        {
            if (Page == ReviewPage.Changes)
            {
                var root = owner.Folder!;
                var snapshot = await Task.Run(() => ReviewGit.ReadAsync(root, request.Token), request.Token);
                if (!Valid(request) || tasks.Current != owner) return;
                if (!string.Equals(root, snapshot.Root, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The repository root changed. Create a new task.");
                status = snapshot;
            }
            else
            {
                var found = await collect();
                if (!Valid(request) || tasks.Current != owner) return;
                owner.Problems = found;
            }
            Render();
            if (Page == ReviewPage.Problems && rows.Length == 0) Say("No compiler diagnostics in the loaded rows of this screen.");
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (ReadFailure(ex))
        {
            if (!Valid(request) || tasks.Current != owner) return;
            status = null;
            Rows([], "Could not refresh this task.");
            Say(ex.Message);
        }
        finally
        {
            if (loading == request)
            {
                loading = null;
                refresh.IsEnabled = true;
            }
        }
    }

    private void Render()
    {
        var task = tasks.Current;
        switch (Page)
        {
            case ReviewPage.Changes:
                Rows(status?.Changes.Select(c => new Row(c.Title, c.State, Change: c)).ToArray() ?? [],
                    task.Folder is null ? "Choose a trusted Git folder to inspect staged, unstaged and new files." : "Working tree clean.");
                break;
            case ReviewPage.Problems:
                Rows(task.Problems.Select(p => new Row(p.Title, p.Body, p)).ToArray(),
                    "Choose Collect from screen to capture errors and warnings from the visible panes.");
                break;
            case ReviewPage.Context:
                Rows(task.Items.Count == 0 ? [] : [new("Review all", "Text for the terminal"),
                    .. task.Items.Select(p => new Row(p.Title, $"{p.Body.Length:N0} characters", p))],
                    "Add a change, a compiler message or selected terminal text to this task.");
                break;
        }
    }

    private void Rows(Row[] entries, string empty)
    {
        rows = entries;
        var task = tasks.Current;
        project.Text = status is not null ? $"{status.Branch}   ·   {status.Summary}   ·   {status.Root}" :
            task.Folder ?? "Local task   ·   Choose a folder to read Git changes";
        ToolTip.SetTip(project, project.Text);
        folder.IsVisible = task.Folder is null;
        refresh.IsVisible = Page == ReviewPage.Problems || Page == ReviewPage.Changes && task.Folder is not null;
        refresh.Content = Page == ReviewPage.Problems ? "Collect from screen" : "Refresh";
        changes.Content = status is null ? "Changes" : $"Changes  {status.Count}";
        problems.Content = $"Problems  {task.Problems.Count}";
        changes.IsEnabled = Page != ReviewPage.Changes;
        problems.IsEnabled = Page != ReviewPage.Problems;
        context.IsEnabled = Page != ReviewPage.Context;
        add.Content = Page == ReviewPage.Context ? "Remove" : "Add to context";
        Counts();
        Filter();
        if (entries.Length == 0) preview.Show(empty);
        Say(Page == ReviewPage.Context ? "Review all shows the exact single-line terminal input. No Enter is sent." :
            Page == ReviewPage.Changes && status?.Missing is { } missing ? missing :
            "Select an excerpt in the preview or add the entire item. Context stays in this window.");
    }

    private void Filter()
    {
        var term = filter.Text?.Trim() ?? "";
        var visible = rows.Where(x => x.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
            x.Detail.Contains(term, StringComparison.OrdinalIgnoreCase)).ToArray();
        list.SelectedIndex = -1;
        list.ItemsSource = visible;
        if (visible.Length > 0) list.SelectedIndex = 0;
        else
        {
            ClearSelection();
            preview.Show(rows.Length == 0 ? "No items." : "No matching items.");
        }
    }

    private void ClearSelection()
    {
        reading?.Cancel();
        displayed = null;
        add.IsEnabled = false;
        send.Content = "Review & send…";
    }

    private async Task SelectAsync()
    {
        ClearSelection();
        if (list.SelectedItem is not Row row || !KeepCurrent()) return;
        if (row.Change is not { } change || status is not { } snapshot)
        {
            displayed = row.Item;
            add.IsEnabled = row.Item is not null;
            if (row.Item is null) send.Content = "Send to…";
            preview.Show(row.Item?.Body ?? new Handoff(tasks.Current.Format()).Inline());
            return;
        }
        using var request = new CancellationTokenSource();
        reading = request;
        preview.Show("Reading changes…");
        try
        {
            var patch = await Task.Run(() => ReviewGit.PreviewAsync(snapshot, change, request.Token), request.Token);
            if (!Valid(request) || !ReferenceEquals(list.SelectedItem, row)) return;
            displayed = new($"{snapshot.Branch} · {change.Title}", patch);
            preview.Show(patch, patch: true);
            add.IsEnabled = patch.Length > 0;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (ReadFailure(ex)) { if (Valid(request)) preview.Show(ex.Message); }
        finally { if (reading == request) reading = null; }
    }

    private void UpdateContext()
    {
        if (!KeepCurrent() || displayed is not { } item) return;
        if (Page == ReviewPage.Context)
        {
            tasks.Current.Remove(item);
            Open(Page);
            return;
        }
        if (preview.Selection is { Length: > 0 } selected) item = item with { Body = selected };
        Say(tasks.Current.Add(item));
        Counts();
    }

    private void Counts()
    {
        var count = tasks.Current.Items.Count;
        context.Content = $"Context  {count}";
        send.IsEnabled = count > 0;
    }

    private void Say(string text) => notice.Text = text.Length > 500 ? text[..500] + "…" : text;
    private void Finish(ReviewRequest result)
    {
        if (KeepCurrent()) dialogs.Close(dialog, result);
    }
    private bool KeepCurrent()
    {
        if (closed || !dialogs.Contains(dialog)) return false;
        if (current()) return true;
        dialogs.Close(dialog);
        return false;
    }
    private bool Valid(CancellationTokenSource request) => !request.IsCancellationRequested && KeepCurrent();
    private static bool ReadFailure(Exception ex) => ex is IOException or UnauthorizedAccessException or
        System.ComponentModel.Win32Exception or ArgumentException or NotSupportedException;

    private static Button Button(string name, WorkspaceButtonVariant kind = WorkspaceButtonVariant.Secondary) =>
        WorkspaceButtonStyle.CreateAction(name, kind);

    private static WrapPanel Bar(params Control[] controls)
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var control in controls)
        {
            control.Margin = new Thickness(0, 0, 7, 3);
            row.Children.Add(control);
        }
        return row;
    }
}
