using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>The same fields create a recipe and review a launch. Launch edits affect only the new session.</summary>
internal sealed class RecipeDialog(TerminalWindow owner, SessionRecipe source, RecipeProfile[] profiles,
    bool saving, Func<Task<string?>> browse)
{
    private readonly Dictionary<Guid, Func<RecipeEdit>> edits = [];
    private readonly TextBox project = new() { Name = "RecipeProject", Text = source.Project };
    private readonly TextBox name = new() { Name = "RecipeName", Text = source.Name, MaxLength = WorkspaceSnapshot.MaximumNameLength };
    private readonly IBrush text = Brush.Parse(owner.DialogTheme.Text);
    private readonly StackPanel rows = new() { Spacing = 14 };
    private readonly TextBlock error = new() { Name = "RecipeError", TextWrapping = TextWrapping.Wrap, IsVisible = false };

    internal static Task<SessionRecipe?> PickAsync(TerminalWindow owner, SessionRecipe[] recipes)
    {
        var list = new ListBox
        {
            Name = "SessionRecipes", MaxHeight = 320,
            ItemsSource = recipes.Select(recipe => $"{recipe.Name}  ·  {recipe.Tabs.Count()} screens  ·  {recipe.Panes.Count} panes").ToArray(),
            SelectedIndex = 0
        };
        AutomationProperties.SetName(list, "Session recipes");
        var cancel = Button("Cancel");
        cancel.IsCancel = true;
        var choose = Button("Review…", true);
        choose.IsDefault = true;
        var dialog = new Window
        {
            Title = "Start session recipe", Width = 560,
            Content = new StackPanel { Margin = new Thickness(16), Spacing = 12, Children = { list, Actions(cancel, choose) } }
        };
        cancel.Click += (_, _) => owner.CloseAlDialog(dialog);
        choose.Click += (_, _) =>
        {
            if (list.SelectedIndex >= 0) owner.CloseAlDialog(dialog, recipes[list.SelectedIndex]);
        };
        return owner.ShowAlDialogAsync<SessionRecipe?>(dialog, () => list.Focus());
    }

    internal Task<SessionRecipe?> ReviewAsync()
    {
        var cancel = Button("Cancel");
        cancel.IsCancel = true;
        var accept = Button(saving ? "Save recipe" : "Start session", true);
        accept.Name = saving ? "SaveRecipe" : "LaunchRecipe";
        var pick = Button("Browse…");
        var nameLabel = saving ? "Recipe name" : "New session name";
        AutomationProperties.SetName(name, nameLabel);
        AutomationProperties.SetName(project, "Project folder");
        var folder = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8, Children = { project, pick } };
        Grid.SetColumn(pick, 1);
        var summary = $"{source.Windows.Length} windows  ·  {source.Tabs.Count()} screens  ·  {source.Panes.Count} panes" + Cpu(source.SessionCpu);
        foreach (var (window, wi) in source.Windows.Select((w, index) => (w, index)))
        foreach (var (tab, ti) in window.Tabs.Select((t, index) => (t, index)))
        {
            var label = tab.DisplayName ?? $"Screen {ti + 1}";
            if (source.Windows.Length > 1) label = $"Window {wi + 1}  ·  {label}";
            rows.Children.Add(Label(label + Cpu(source.Screens.TryGetValue(tab.Id, out var limit) ? limit : null), bold: true));
            foreach (var pane in tab.Root.EnumeratePanes()) AddPane(pane);
        }
        var intro = saving
            ? "Check each folder. Folders inside the project will follow it. Optional commands are saved locally. Keep secrets out."
            : "Review every launch. Relative paths follow the project. Fixed paths stay where shown. Commands require a second review.";
        var content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 8,
            Children =
            {
                Label(summary, bold: true), Label(nameLabel), name, Label("Project folder"), folder, Label(intro),
                new ScrollViewer { Content = rows, MaxHeight = Math.Clamp(owner.ClientSize.Height - 390, 180, 470) },
                error, Actions(cancel, accept)
            }
        };
        error.Foreground = text;
        var dialog = new Window { Title = saving ? "Save session recipe" : "Review session recipe", Width = 670, Content = content };
        pick.Click += async (_, _) =>
        {
            if (await browse() is { } path && owner.IsAlDialogOpen(dialog)) project.Text = path;
        };
        cancel.Click += (_, _) => owner.CloseAlDialog(dialog);
        accept.Click += async (_, _) =>
        {
            content.IsEnabled = false;
            try
            {
                var values = edits.ToDictionary(item => item.Key, item => item.Value());
                var title = name.Text ?? "";
                var root = project.Text ?? "";
                var result = await Task.Run(() => source.Edit(title, root, values));
                if (owner.IsAlDialogOpen(dialog)) owner.CloseAlDialog(dialog, result);
            }
            catch (Exception failure) when (failure is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                error.Text = failure.Message;
                error.IsVisible = true;
            }
            finally { content.IsEnabled = true; }
        };
        return owner.ShowAlDialogAsync<SessionRecipe?>(dialog, () => { name.Focus(); name.SelectAll(); });
    }

    private void AddPane(WorkspacePaneSnapshot pane)
    {
        var settings = source.Panes[pane.Id];
        var title = pane.DisplayName ?? $"Pane {edits.Count + 1}";
        var profile = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = profiles,
            SelectedIndex = RecipeProfile.Match(profiles, pane)
        };
        AutomationProperties.SetName(profile, title + " profile");
        var folder = new TextBox { Text = settings.Folder };
        AutomationProperties.SetName(folder, title + " folder");
        var hint = Label("");
        var command = new TextBox { Text = settings.Command, MaxLength = 1024, Watermark = "Optional command to insert without Enter" };
        AutomationProperties.SetName(command, title + " command");
        var review = new CheckBox { Content = "Offer this command after opening", IsChecked = false, Foreground = text };
        var body = new StackPanel { Spacing = 5, Children = { Label(title + Cpu(settings.Cpu)), profile, folder, hint, command } };
        if (!saving && settings.Command is not null) body.Children.Add(review);
        rows.Children.Add(body);
        void Update()
        {
            var choice = profile.SelectedItem as RecipeProfile;
            hint.Text = choice is null ? "Saved profile unavailable. Choose a replacement above."
                : RecipePaths.Resolve(project.Text ?? "", folder.Text ?? "") ?? "Enter a local path or a folder inside the project.";
            command.IsVisible = choice is { Account: null } && (saving || settings.Command is not null);
            review.IsVisible = command.IsVisible;
        }
        project.TextChanged += (_, _) => Update();
        folder.TextChanged += (_, _) => Update();
        profile.SelectionChanged += (_, _) => Update();
        Update();
        edits.Add(pane.Id, () =>
        {
            if (profile.SelectedItem is not RecipeProfile selected)
                throw new InvalidDataException($"Choose an available profile for {title}.");
            var offer = selected.Account is null && (saving || review.IsChecked == true);
            return new(selected.Shell, selected.Account, folder.Text ?? "",
                offer && !string.IsNullOrWhiteSpace(command.Text) ? command.Text : null);
        });
    }

    private TextBlock Label(string value, bool bold = false) => new()
    {
        Text = value, Foreground = text, TextWrapping = TextWrapping.Wrap,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal
    };

    private static string Cpu(int? points) => points is { } limit ? $"  ·  CPU {limit / 100m:0.##}%" : "";

    private static Button Button(string label, bool primary = false) => WorkspaceButtonStyle.CreateAction(label,
        primary ? WorkspaceButtonVariant.Primary : WorkspaceButtonVariant.Secondary);

    private static StackPanel Actions(params Button[] buttons)
    {
        var result = new StackPanel { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Orientation = Orientation.Horizontal };
        foreach (var button in buttons) result.Children.Add(button);
        return result;
    }
}
