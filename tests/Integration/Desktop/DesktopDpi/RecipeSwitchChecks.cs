using AL.Desktop;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static SubstituteSessionHost;

/// <summary>Exercise the actual review dialog and protected store. Never launch a process in this test.</summary>
internal static class RecipeSwitchChecks
{
    internal static void Run(TerminalWindow window, Action<DesktopFeatures> apply)
    {
        var shells = window.Controller.Shells;
        try
        {
            window.Controller.Shells = ["cmd"];
            CheckReview(window, apply);
        }
        finally { window.Controller.Shells = shells; }
    }

    private static void CheckReview(TerminalWindow window, Action<DesktopFeatures> apply)
    {
        var root = DesktopDataFolder.Resolve("Recipes", "AL-recipe-tests", "No test recipe storage.", out var isolated);
        if (!isolated || Directory.Exists(root)) throw new InvalidOperationException("Expected a fresh isolated recipe folder.");
        var host = AlDialogHost.For(window);
        var original = window.settings.Current.Features;
        var store = SessionRecipeStore.Open();
        var pane = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd");
        var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), pane.Id, pane, "Code");
        var layout = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Normal, null, tab.Id,
            [tab], new WorkspaceScreenLeaf(tab.Id));
        var recipe = new SessionRecipe("Original", root, [layout],
            new() { [pane.Id] = new(".", null, null) }, null, new());
        store.Save(recipe);
        var opened = 0;
        var project = 0;
        Func<bool> Access()
        {
            var allowed = window.Options.Features.Capture(DesktopFeature.Recipes);
            var expected = project;
            return () => allowed() && expected == project;
        }

        var editor = new RecipeEditor(new(), window.Seen, window.Seen, window.Dialogs, window.Notices,
            window.Services.Accounts, window.Programs.Launch, () => true, TerminalWindow.IsMainSnapshotFailure, Access,
            new(window.Workspace, window.paneState, window.Notices, () => recipe.Snapshot(window.Workspace.Id),
                () => [window.paneState], _ => Task.FromResult(new WorkspaceBudget("", null, new Dictionary<Guid, int>()))),
            new(window.statusBar.Activity, (_, _, _) =>
            {
                opened++;
                return Task.FromResult(Array.Empty<RecipeDestination>());
            }, TerminalWindow.IsMainSnapshotFailure));

        var saving = editor.SaveRecipeAsync();
        Review(saving);
        Field("RecipeName").Text = "Should not be saved";
        Field("RecipeProject").Text = root;
        project++;
        Accept(saving, "SaveRecipe");
        if (store.List() is not { Items: [{ Name: "Original" }], Unavailable: 0 })
            throw new InvalidOperationException("A stale review changed the stored recipe.");

        Start(disable: true);
        if (opened != 0) throw new InvalidOperationException("A disabled recipe started from an old review.");
        Start(disable: false);
        if (opened != 1) throw new InvalidOperationException("A new recipe review must launch exactly once.");
        RecipeCommandChecks.Run(window, root, apply);

        void Start(bool disable)
        {
            var starting = editor.StartRecipeAsync();
            WaitUntil(() => starting.IsCompleted || Shown<ListBox>().Any(list => list.Name == "SessionRecipes"),
                "No choice of recipes.");
            Click(Shown<Button>().Single(button => Equals(button.Content, "Review…")));
            Review(starting);
            if (disable)
            {
                apply(original.With(DesktopFeature.Recipes, false));
                apply(original);
            }
            Accept(starting, "LaunchRecipe");
        }

        IEnumerable<T> Shown<T>() where T : Control => host.Surface?.GetVisualDescendants().OfType<T>() ?? [];
        TextBox Field(string name) => Shown<TextBox>().Single(box => box.Name == name);
        void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        void Review(Task operation)
        {
            WaitUntil(() => operation.IsCompleted || Shown<TextBox>().Any(box => box.Name == "RecipeName"),
                "Recipe review did not open.");
            if (operation.IsCompleted) throw new InvalidOperationException("Recipe operation ended before review.");
            VisualConsistencyChecks.Flush(window);
        }

        void Accept(Task operation, string button)
        {
            Click(Shown<Button>().Single(control => control.Name == button));
            WaitUntil(() => operation.IsCompleted || Shown<TextBlock>().Any(label => label.Name == "RecipeError" && label.IsVisible),
                "No result after recipe review.");
            if (!operation.IsCompleted)
                throw new InvalidOperationException(Shown<TextBlock>().Single(label => label.Name == "RecipeError").Text);
            Wait(operation);
        }
    }
}
