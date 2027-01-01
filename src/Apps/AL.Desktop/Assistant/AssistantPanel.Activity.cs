using AL.Memory;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class AssistantPanel
{
    private void ShowRows(IEnumerable<ActivityItem> rows)
    {
        displayed.Clear();
        displayed.AddRange(rows);
        list.ItemsSource = displayed.ToArray();
        SyncQuickView();
    }

    private ActivityQuery Filter(bool balanced = false)
    {
        var decisions = page == Page.Memory;
        var to = !decisions && period.SelectedIndex == 5 ? DateTimeOffset.MaxValue : DateTimeOffset.UtcNow;
        var from = decisions ? DateTimeOffset.MinValue : AssistantEvidence.Since(period.SelectedIndex, to);
        return new(Selection, from, to, search.IsVisible ? search.Text?.Trim() ?? "" : "",
            Unread: !decisions && period.SelectedIndex == 5, Decisions: decisions,
            Limit: balanced ? 250 : 50, Balanced: balanced, ExcludeDecisions: balanced && notes.IsChecked != true);
    }

    private async Task LoadAsync(bool append, bool quiet = false)
    {
        loading?.Cancel();
        if (showingAnswer || request is not null || recording is not null) return;
        using var operation = new CancellationTokenSource();
        loading = operation;
        try
        {
            var empty = service.Options.Projects.Length == 0;
            setup.IsVisible = empty;
            SyncQuickView();
            remember.IsEnabled = !empty;
            more.IsVisible = read.IsVisible = handoff.IsVisible = false;
            if (empty)
            {
                summary.Text = "Choose projects to see activity across your sessions.";
                status.Text = service.Coverage;
                ShowRows([]);
                return;
            }
            if (!append) query = Filter();
            if (query is null) return;
            var filter = append ? query with { Cursor = result?.Next } : query;
            using var progress = quiet ? null : thinking.Begin(append ? "Reading more activity…" : "Reading local activity…");
            var token = operation.Token;
            var data = await service.Store.QueryAsync(filter, token);
            token.ThrowIfCancellationRequested();
            if (page == Page.Attention)
            {
                var failures = await service.Store.FailuresAsync(filter.Projects, filter.From, filter.To, token, filter.Unread);
                token.ThrowIfCancellationRequested();
                var waiting = service.Waiting.Where(w => filter.Projects.Contains(w.ProjectId) && service.StillWaiting(w)).ToArray();
                ShowRows(waiting.Concat(failures));
                summary.Text = $"{waiting.Length} waiting · {failures.Count}{(failures.Count == 256 ? "+" : "")} failed in range";
            }
            else
            {
                var rows = append ? displayed.Concat(data.Items).ToArray() : data.Items.ToArray();
                ShowRows(rows);
                more.IsVisible = data.Next is not null;
                read.IsVisible = filter.Unread && data.Next is null && filter.Search.Length == 0 && rows.Length > 0;
                var count = data.Summary.Sum(item => item.Count);
                summary.Text = count == 0 ? "No recorded activity in this range." :
                    $"{count:N0} {(filter.Decisions ? "decisions" : "events")} · {data.Summary.Count} projects";
            }
            result = data;
            handoff.IsVisible = displayed.Count > 0;
            var profile = service.Options.Profile;
            status.Text = service.Coverage.Length > 0 ? service.Coverage : page == Page.Ask
                ? (profile is null ? "Local only" : AskProvider.Label(profile)) + " · Gaps possible while closed"
                : "Recorded sources only · Gaps possible while closed";
            if (page != Page.Ask && service.LastCompleteImport is { } updated)
                status.Text += $" · Last full import {updated:t}";
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (AssistantOptions.Expected(e))
        {
            if (!operation.IsCancellationRequested)
                status.Text = "Activity unavailable. Check your settings or refresh.";
        }
        finally { if (loading == operation) loading = null; }
    }

    private async Task MarkReadAsync()
    {
        if (query is not { Unread: true, Search.Length: 0 } filter || result is not { Next: null } view) return;
        var revision = service.Revision;
        if (!await owner.ReviewAssistantTextAsync("Mark as reviewed",
            $"Acknowledge {displayed.Count} recorded changes in this view? Later arrivals will stay unread.",
            "Mark reviewed") || revision != service.Revision || view != result) return;
        using (thinking.Begin("Marking reviewed…"))
            foreach (var id in filter.Projects)
            {
                if (revision != service.Revision) return;
                await service.Store.MarkReadAsync(id, view.Through, CancellationToken.None);
            }
        Reload();
    }

    private async Task RememberAsync()
    {
        var options = service.Options;
        var revision = service.Revision;
        if (options.Projects.Length == 0) return;
        var project = new ComboBox { ItemsSource = options.Projects, SelectedIndex = Math.Max(0, projects.SelectedIndex - 1),
            HorizontalAlignment = HorizontalAlignment.Stretch };
        var origin = new ComboBox { Name = "AssistantDecisionSource", HorizontalAlignment = HorizontalAlignment.Stretch };
        ActivityItem[] candidates = [];
        void Sources()
        {
            if (project.SelectedItem is not MemoryProject selected) return;
            candidates = displayed.Where(item => item.ProjectId == selected.Id).Take(50).ToArray();
            origin.ItemsSource = new[] { "No source" }.Concat(candidates.Select(item =>
                $"{(item.Kind == "decision" ? "Supersedes" : "Based on")} · {AssistantEvidence.When(item)} · {item.Title} · " +
                item.Detail[..Math.Min(item.Detail.Length, 48)].ReplaceLineEndings(" "))).ToArray();
            origin.SelectedIndex = 0;
        }
        project.SelectionChanged += (_, _) => Sources();
        Sources();
        var body = new TextBox { Name = "AssistantDecision", Watermark = "What did you decide, and why?",
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = 4000, Height = 140 };
        var dialog = new Window { Width = 480, SizeToContent = SizeToContent.Height, Title = "Save a decision" };
        var save = WorkspaceButtonStyle.CreateAction("Save decision", WorkspaceButtonVariant.Primary);
        var cancel = WorkspaceButtonStyle.CreateAction("Cancel", WorkspaceButtonVariant.Secondary);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => owner.CloseAlDialog(dialog);
        save.IsEnabled = false;
        body.TextChanged += (_, _) => save.IsEnabled = !string.IsNullOrWhiteSpace(body.Text);
        save.Click += (_, _) => owner.CloseAlDialog(dialog, true);
        dialog.Content = new StackPanel { Margin = new Thickness(14), Spacing = 8, Children =
        {
            project, origin, body, Label("Local only unless explicitly included in a reviewed request.", muted),
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, save } }
        }};
        if (!await owner.ShowAlDialogAsync<bool>(dialog, () => body.Focus()) ||
            revision != service.Revision || project.SelectedItem is not MemoryProject selected ||
            string.IsNullOrWhiteSpace(body.Text)) return;
        var source = origin.SelectedIndex > 0 ? candidates[origin.SelectedIndex - 1] : null;
        using var saving = thinking.Begin("Saving decision…");
        if (source is not null && (source.ProjectId != selected.Id ||
            await service.Store.FindAsync(selected.Id, source.Key, default) is null || revision != service.Revision))
        {
            status.Text = "The selected source is unavailable. No decision was saved.";
            return;
        }
        await service.AddDecisionAsync(new($"decision/{Guid.NewGuid():N}", selected.Id,
            DateTimeOffset.UtcNow, "decision", source?.Kind == "decision" ? "Updated decision" : "Decision", body.Text.Trim(),
            Target: source?.Key ?? ""));
        if (!connected || revision != service.Revision) return;
        owner.Notify("Decision saved locally.", NoticeSeverity.Success);
        projects.SelectedIndex = project.SelectedIndex + 1;
        search.Text = "";
        Reload();
    }

    private async Task HandoffAsync()
    {
        if (displayed.Count == 0) return;
        var revision = service.Revision;
        var lines = displayed.Take(32).Select(item =>
        {
            var reference = item.Kind is "ci" or "git" ? " · " + item.Target : "";
            return $"{AssistantEvidence.When(item)} [{AssistantEvidence.Project(service.Options, item.ProjectId)}] {item.Title} · {item.Detail}{reference}";
        }).ToArray();
        var draft = string.Join("\n", lines);
        var input = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 245,
            MaxLength = 16000, Text = $"Goal: {previousQuestion ?? ""}\nReviewed evidence:\n{draft[..Math.Min(draft.Length, 12000)]}\nNext steps: " };
        var dialog = new Window { Title = "Review handoff", Width = 590, SizeToContent = SizeToContent.Height };
        var next = WorkspaceButtonStyle.CreateAction("Choose destination…", WorkspaceButtonVariant.Primary);
        var cancel = WorkspaceButtonStyle.CreateAction("Cancel", WorkspaceButtonVariant.Secondary);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => owner.CloseAlDialog(dialog);
        next.Click += (_, _) => owner.CloseAlDialog(dialog, true);
        dialog.Content = new StackPanel { Margin = new Thickness(14), Spacing = 10, Children =
        {
            Label($"{lines.Length} selected · Up to 12,000 characters. Remove sensitive details before choosing a destination.", muted),
            input, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, next } }
        }};
        if (await owner.ShowAlDialogAsync<bool>(dialog) && await service.StillAllowedAsync(revision, default) &&
            !string.IsNullOrWhiteSpace(input.Text)) await owner.AssistantHandoffAsync(input.Text, revision);
    }
}
