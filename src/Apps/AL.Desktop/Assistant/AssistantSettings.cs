using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class AssistantSettings
{
    private sealed record ProjectFields(WorkspaceProject Project, CheckBox Enabled, TextBox Git, TextBox Reports);

    private readonly Window dialog = new() { Title = "AL Assistant", Width = 620, Height = 580 };
    private readonly List<ProjectFields> projects = [];
    private readonly TextBlock feedback = Text("");
    private readonly TextBox retention = new() { Width = 75 };
    private readonly CheckBox suggestions = new() { Content = "Show waiting panes in Ask from 08:00 to 22:00" };
    private readonly AskProfilePicker picker;
    private readonly TerminalWindow owner;
    private readonly AssistantOptions original;
    private readonly Button save = Action("Save", WorkspaceButtonVariant.Primary);

    internal AssistantSettings(TerminalWindow owner, AssistantOptions options, WorkspaceProjectCatalog catalog)
    {
        this.owner = owner;
        original = options;
        picker = new(options.Profile);
        retention.Text = options.Days.ToString();
        suggestions.IsChecked = options.Suggestions;
        var body = new StackPanel
        {
            Spacing = 9, Margin = new Thickness(0, 0, 10, 0),
            Children =
            {
                Text("One assistant profile for all windows", true), picker,
                Text("The provider may process requests in the cloud. AL asks before sharing a project."),
                Text("Local project memory", true),
                Text("Select projects to record session and agent metadata. Optional folders allow AL to read Git history and local CI results. Only select trusted locations.")
            }
        };
        foreach (var project in catalog.Projects.OrderBy(p => p.Name))
        {
            var current = options.Projects.FirstOrDefault(p => p.Id == project.Id);
            var enabled = new CheckBox { Content = project.Name, IsChecked = current is not null };
            var git = new TextBox { Watermark = "Trusted Git root (optional)", Text = current?.Repository };
            var ci = new TextBox { Watermark = "CI results folder (optional)", Text = current?.Reports };
            var locations = new StackPanel { Spacing = 4, IsVisible = enabled.IsChecked == true,
                Children = { Location(git), Location(ci) } };
            enabled.IsCheckedChanged += (_, _) => locations.IsVisible = enabled.IsChecked == true;
            projects.Add(new(project, enabled, git, ci));
            body.Children.Add(enabled);
            body.Children.Add(locations);
        }
        if (projects.Count == 0) body.Children.Add(Text("Create a project in Explorer and assign a session to it first."));
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { Text("Keep activity for 1–365 days"), retention } });
        body.Children.Add(suggestions);
        body.Children.Add(Text("Decisions stay until deleted. Removing a project deletes its activity and decisions. Changing a folder removes its previous evidence. Each import reads up to 200 commits and the 200 newest local reports."));
        var cancel = Action("Cancel");
        cancel.IsCancel = true;
        cancel.Click += (_, _) => owner.CloseAlDialog(dialog);
        save.Name = "SaveAssistantSettings";
        save.Click += (_, _) => _ = UiCommand.RunAsync(SubmitAsync, "AL Assistant");
        var footer = new StackPanel { Spacing = 6, Children =
        {
            feedback, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8, Children = { cancel, save } }
        }};
        DockPanel.SetDock(footer, Dock.Bottom);
        dialog.Content = new DockPanel { Margin = new Thickness(16), Children = { footer, new ScrollViewer { Content = body } } };
    }

    private Control Location(TextBox path)
    {
        var choose = Action("Browse…");
        DockPanel.SetDock(choose, Dock.Right);
        choose.Click += async (_, _) =>
        {
            if (await owner.PickAssistantFolderAsync(path.Watermark ?? "Choose folder") is { } folder) path.Text = folder;
        };
        return new DockPanel { Children = { choose, path } };
    }

    private static Button Action(string title, WorkspaceButtonVariant variant = WorkspaceButtonVariant.Secondary) =>
        WorkspaceButtonStyle.CreateAction(title, variant);

    private static TextBlock Text(string text, bool heading = false) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
        FontWeight = heading ? FontWeight.SemiBold : FontWeight.Normal
    };

    internal Task<bool> ShowAsync() => owner.ShowAlDialogAsync<bool>(dialog);

    private bool warned;
    private async Task SubmitAsync()
    {
        if (!int.TryParse(retention.Text, out var days) || days is < 1 or > 365 || !picker.Valid)
        {
            feedback.Text = "Check your profile and retention period.";
            return;
        }
        var selected = projects.Where(row => row.Enabled.IsChecked == true)
            .Select(row => new MemoryProject(row.Project.Id, row.Project.Name, Folder(row.Git), Folder(row.Reports))).ToArray();
        var next = new AssistantOptions(selected, picker.Selected, days, suggestions.IsChecked == true);
        if (!warned && (original.Ids.Except(next.Ids).Any() || days < original.Days ||
            original.Projects.Any(old => selected.Any(row => old.Id == row.Id &&
                (old.Repository is not null && old.Repository != row.Repository ||
                 old.Reports is not null && old.Reports != row.Reports)))))
        {
            warned = true;
            feedback.Text = "Changing sources or shortening retention deletes saved activity. Select Save again to confirm.";
            return;
        }
        var service = AssistantService.Shared;
        if (service.Options != original)
        {
            feedback.Text = "Settings changed in another window. Reopen this dialog.";
            return;
        }
        save.IsEnabled = false;
        feedback.Text = "Saving…";
        try
        {
            foreach (var path in selected.SelectMany(row => new[] { row.Repository, row.Reports }).OfType<string>())
                LocalFiles.CheckFolder(path);
            if (!await service.SaveAsync(next, original))
            {
                feedback.Text = "Settings changed in another window. Reopen this dialog.";
                return;
            }
            owner.CloseAlDialog(dialog, true);
        }
        catch (Exception e) when (AssistantOptions.Expected(e))
        {
            feedback.Text = "Could not apply settings. Check the local folders and available disk space.";
        }
        finally { save.IsEnabled = true; }

        static string? Folder(TextBox box) => string.IsNullOrWhiteSpace(box.Text) ? null : box.Text.Trim();
    }
}
