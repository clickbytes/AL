using AL.Memory;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>Asks the person for a decision of their own, its project and the row that it is based on.</summary>
internal static class DecisionDialog
{
    internal static async Task<DecisionDraft?> ShowAsync(TerminalWindow owner, MemoryProject[] projects, int selected,
        IReadOnlyList<ActivityItem> shown, IBrush muted)
    {
        var project = new ComboBox
        {
            ItemsSource = projects, SelectedIndex = Math.Max(0, selected),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var origin = new ComboBox
        {
            Name = "AssistantDecisionSource", HorizontalAlignment = HorizontalAlignment.Stretch
        };
        ActivityItem[] candidates = [];
        static string Describe(ActivityItem item)
        {
            var link = item.Kind == "decision" ? "Supersedes" : "Based on";
            var detail = item.Detail[..Math.Min(item.Detail.Length, 48)].ReplaceLineEndings(" ");
            return $"{link} · {AssistantEvidence.When(item)} · {item.Title} · {detail}";
        }
        void Sources()
        {
            if (project.SelectedItem is not MemoryProject chosen) return;
            candidates = shown.Where(item => item.ProjectId == chosen.Id).Take(50).ToArray();
            origin.ItemsSource = new[] { "No source" }.Concat(candidates.Select(Describe)).ToArray();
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
            project, origin, body,
            AssistantLook.Label("Local only unless explicitly included in a reviewed request.", muted),
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, save } }
        }};
        if (!await owner.ShowAlDialogAsync<bool>(dialog, () => body.Focus()) ||
            project.SelectedItem is not MemoryProject target || string.IsNullOrWhiteSpace(body.Text)) return null;
        var source = origin.SelectedIndex > 0 ? candidates[origin.SelectedIndex - 1] : null;
        return new(target, source, body.Text);
    }
}
