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
    private readonly TextBox retention = new() { Name = "AssistantRetentionDays", Width = 75 };
    private readonly CheckBox suggestions = new() { Content = "Show waiting panes in Ask from 08:00 to 22:00" };
    private readonly AskProfilePicker picker;
    private readonly AssistantVoiceSettings? voice;
    private readonly Func<bool> currentWindow;
    private readonly IDialogs dialogs;
    private readonly AssistantService service;
    private readonly AssistantOptions original;
    private AssistantVoiceOptions originalVoice;
    private readonly Button save = Action("Save", WorkspaceButtonVariant.Primary);
    private readonly TabControl sections = new() { Name = "AssistantSettingsPages" };
    private bool openedGeneral;

    internal AssistantSettings(IDialogs dialogs, AssistantService service, AgentAccounts accounts,
        VoiceServices devices, WorkspaceProjectCatalog catalog, bool voiceFirst, bool speech, Func<bool> currentWindow)
    {
        this.currentWindow = currentWindow;
        this.dialogs = dialogs;
        this.service = service;
        var options = original = service.Options;
        originalVoice = service.Voice;
        picker = new(options.Profile, accounts);
        if (speech)
        {
            voice = new(originalVoice, devices);
            picker.ProviderChanged += () => voice.ShowProvider(picker.ProviderName);
            voice.ShowProvider(picker.ProviderName);
        }
        feedback.Name = "AssistantSaveFeedback";
        retention.Text = options.Days.ToString();
        suggestions.IsChecked = options.Suggestions;
        var projectCount = Text("", true);
        projectCount.Name = "AssistantProjectCount";
        void CountProjects() => projectCount.Text =
            $"Projects in AL Explorer  ·  {projects.Count(row => row.Enabled.IsChecked == true)} of {projects.Count} enabled";
        var body = new StackPanel
        {
            Spacing = 9, Margin = new Thickness(0, 0, 10, 0),
            Children =
            {
                Text("Account and model for all windows", true), picker,
                Text("Global chat needs no project. Enter opens a review. Send or Ctrl+Enter sends directly to the selected provider."),
                projectCount,
                Text("Enable project memory here. Choose a project in Ask AL to ask about its activity. " +
                    "Only add trusted folders for Git history and CI results.")
            }
        };
        if (service.SettingsUnreadable)
            body.Children.Insert(0, Text("AL could not read your saved selection. The memory of your projects is still on this computer. Select the projects again and save.", true));
        foreach (var project in catalog.Projects.OrderBy(p => p.Name))
        {
            var current = options.Projects.FirstOrDefault(p => p.Id == project.Id);
            var enabled = new CheckBox { Content = project.Name, IsChecked = current is not null };
            var git = new TextBox { Watermark = "Trusted Git root (optional)", Text = current?.Repository };
            var ci = new TextBox { Watermark = "CI results folder (optional)", Text = current?.Reports };
            var locations = new StackPanel { Spacing = 4, IsVisible = enabled.IsChecked == true,
                Children = { Location(git), Location(ci) } };
            var state = Text("");
            void Update()
            {
                locations.IsVisible = enabled.IsChecked == true;
                state.Text = locations.IsVisible ? "Memory on" : "Memory off";
                CountProjects();
            }
            enabled.IsCheckedChanged += (_, _) => Update();
            projects.Add(new(project, enabled, git, ci));
            Update();
            DockPanel.SetDock(state, Dock.Right);
            body.Children.Add(new DockPanel { Margin = new Thickness(2, 0), Children = { state, enabled } });
            body.Children.Add(locations);
        }
        CountProjects();
        body.Children.Add(Text("Missing a project? Use New project… and Assign session to project… in the command palette. " +
            "Opening a folder does not register a project."));
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { Text($"Keep activity for {AssistantOptions.MinimumDays}–{AssistantOptions.MaximumDays} days"), retention } });
        body.Children.Add(suggestions);
        body.Children.Add(Text("Decisions stay until deleted. Removing a project deletes its activity and decisions. Changing a folder removes its previous evidence. Each import reads up to 200 commits and the 200 newest local reports."));
        var cancel = Action("Cancel");
        cancel.IsCancel = true;
        cancel.Click += (_, _) => dialogs.Close(dialog);
        save.Name = "SaveAssistantSettings";
        save.Click += (_, _) => _ = UiCommand.RunAsync(SubmitAsync, "AL Assistant");
        var footer = new StackPanel { Spacing = 6, Children =
        {
            feedback, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8, Children = { cancel, save } }
        }};
        DockPanel.SetDock(footer, Dock.Bottom);
        sections.Items.Add(new TabItem { Header = "Global & projects", FontSize = 15, Content = new ScrollViewer { Content = body } });
        if (voice is not null)
            sections.Items.Add(new TabItem { Header = "Ask AL voice", FontSize = 15, Content = new ScrollViewer { Content = voice } });
        sections.Items.Add(new TabItem { Header = "Privacy & data", FontSize = 15, Content = DataRetentionView.Create(options.Days) });
        sections.SelectedIndex = voiceFirst ? 1 : 0;
        openedGeneral = !voiceFirst;
        sections.SelectionChanged += (_, _) => openedGeneral |= sections.SelectedIndex == 0;
        sections.Margin = new Thickness(0, 0, 0, 10);
        dialog.Content = new DockPanel
        {
            Margin = new Thickness(16), Height = 546, Children = { footer, sections }
        };
    }

    private Control Location(TextBox path)
    {
        var choose = Action("Browse…");
        DockPanel.SetDock(choose, Dock.Right);
        choose.Click += async (_, _) =>
        {
            if (await dialogs.PickFolderAsync(path.Watermark ?? "Choose folder") is { } folder) path.Text = folder;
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

    internal Task<bool> ShowAsync(AssistantDialog owner) => owner.ShowAsync(dialog, () =>
    {
        if (sections.SelectedIndex == 1) voice?.FocusDevice();
    });

    private AssistantOptions? warned;
    private async Task SubmitAsync()
    {
        // The voice page alone never reaches project memory.
        var next = openedGeneral ? ReadSelection() : null;
        if (openedGeneral && next is null)
        {
            sections.SelectedIndex = 0;
            feedback.Text = "Check your profile and retention period.";
            return;
        }
        if (next is not null && DeletesActivity(next) &&
            (warned is null || warned.Days != next.Days || !warned.Projects.SequenceEqual(next.Projects)))
        {
            warned = next;
            var count = Removed().Length;
            var removal = count switch
            {
                0 => "",
                1 => "Clearing one project deletes its activity and saved decisions. ",
                _ => $"Clearing {count} projects deletes their activity and saved decisions. "
            };
            feedback.Text = removal + "Source or retention changes may remove activity. Select Save again to confirm.";
            return;
        }
        save.IsEnabled = false;
        feedback.Text = "Saving…";
        try
        {
            if (await SaveAsync(next)) dialogs.Close(dialog, true);
            else feedback.Text = "Settings changed in another window. Reopen this dialog.";
        }
        catch (Exception e) when (AssistantOptions.Expected(e))
        {
            feedback.Text = "Could not apply settings. Check the local folders and available disk space.";
        }
        finally { save.IsEnabled = true; }
    }

    private async Task<bool> SaveAsync(AssistantOptions? next)
    {
        if (!currentWindow() || next is not null && service.Options != original) return false;
        foreach (var path in next?.Projects.SelectMany(row => new[] { row.Repository, row.Reports }).OfType<string>() ?? [])
            LocalFiles.CheckFolder(path);
        if (voice is not null)
        {
            var spoken = voice.Read();
            if (!await service.SaveVoiceAsync(spoken, originalVoice)) return false;
            // A later failure can be retried without reporting a change from another window.
            originalVoice = spoken;
        }
        return next is null || currentWindow() && await service.SaveAsync(next, original, Removed());
    }

    private AssistantOptions? ReadSelection()
    {
        if (!int.TryParse(retention.Text, out var days) ||
            days is < AssistantOptions.MinimumDays or > AssistantOptions.MaximumDays || !picker.Valid) return null;
        var selected = projects.Where(row => row.Enabled.IsChecked == true)
            .Select(row => new MemoryProject(row.Project.Id, row.Project.Name, Folder(row.Git), Folder(row.Reports))).ToArray();
        return new(selected, picker.Selected, days, suggestions.IsChecked == true);

        static string? Folder(TextBox box) => string.IsNullOrWhiteSpace(box.Text) ? null : box.Text.Trim();
    }

    // Only a project that was on this page and was cleared here. One missing from the list is not a decision of the user.
    private Guid[] Removed() => projects.Where(row => row.Enabled.IsChecked != true)
        .Select(row => row.Project.Id).Intersect(original.Ids).ToArray();

    private bool DeletesActivity(AssistantOptions next) => Removed().Length > 0 || next.Days < original.Days ||
        original.Projects.Any(old => next.Projects.Any(row => old.Id == row.Id &&
            (old.Repository is not null && old.Repository != row.Repository ||
             old.Reports is not null && old.Reports != row.Reports)));
}
