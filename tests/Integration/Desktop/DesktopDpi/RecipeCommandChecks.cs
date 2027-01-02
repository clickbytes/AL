using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static SubstituteSessionHost;

/// <summary>Exercise both approvals and the real paste path. Account for each write at the terminal boundary.</summary>
internal static class RecipeCommandChecks
{
    internal static void Run(TerminalWindow owner, string root, Action<DesktopFeatures> apply)
    {
        using var host = new SubstituteSessionHost();
        var window = new TerminalWindow(diagnostic: true, workspace: WorkspaceContext.Create(), services: owner.Services)
            { Width = 1000, Height = 720 };
        try
        {
            host.Serve(window.Controller);
            window.Show();
            window.Activate();
            WaitUntil(() => !window.BlocksTerminalInput, "Recipe terminal did not settle.");
            CheckOffers(window, root, apply);
        }
        finally
        {
            Wait(window.CloseForRestoreRollbackAsync());
            owner.Activate();
        }
    }

    private static void CheckOffers(TerminalWindow window, string root, Action<DesktopFeatures> apply)
    {
        const string command = "echo Łódź";
        var writer = new SessionInfo(Guid.NewGuid(), "cmd", 12500, 1, 1, true, false);
        var view = ConnectedFixture.ShowScreen(window, writer);
        view.Terminal.Focus();
        VisualConsistencyChecks.Flush(window);
        var writes = new List<(SessionTarget Target, string Text)>();
        view.Terminal.PasteWrite = (_, target, part) =>
        {
            writes.Add((target, part));
            return Task.FromResult(true);
        };

        var screen = window.paneState.DisplayedScreen ?? throw new InvalidOperationException("No recipe screen.");
        var first = new WorkspacePaneSnapshot(view.PaneId, "cmd");
        var second = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd");
        var split = new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Horizontal, 50, first, second);
        var tab = new WorkspaceTabSnapshot(screen, first.Id, split, "Build");
        var layout = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Normal, null, screen,
            [tab], new WorkspaceScreenLeaf(screen));
        var folder = Directory.CreateDirectory(Path.Combine(root, "vanished"));
        var source = new SessionRecipe("Build", root, [layout],
            new() { [first.Id] = new(".", command, null), [second.Id] = new(folder.Name, null, null) }, null, new());
        var dialogs = AlDialogHost.For(window);
        var declined = Review(false);
        var approved = Review(true);
        if (declined.Panes[first.Id].Command is not null || approved.Panes[first.Id].Command != command)
            throw new InvalidOperationException("A saved command must be explicitly selected for this launch.");
        folder.Delete(); // The second pane loses its folder between the review and the launch.

        WorkspacePaneSnapshot? Binding(Guid id) => approved.Leaves.SingleOrDefault(pane => pane.Id == id);
        var started = new List<Guid>();
        var destination = new RecipeDestination(window.paneState, window.statusBar.Activity, window.Notices, window.Seen,
            Binding, () => null, () => { }, () => Task.CompletedTask,
            new(window.paneState, window.Seen, window.Seen, Binding, (_, _) => throw new InvalidOperationException(),
                (id, pane, _) =>
                {
                    started.Add(pane);
                    return Task.FromResult(id == screen && pane == first.Id);
                }),
            new(window.paneState, window.Seen, window.Seen, window.Seen, window.Dialogs, window.Notices,
                window.Navigate, window.InputScopes, id => id == screen, () => view.Terminal.Focus(), shell => shell));
        var launcher = new RecipeLauncher(window.statusBar.Activity, (_, _, _) => Task.FromResult(new[] { destination }),
            failure => failure is InvalidDataException);
        var original = window.settings.Current.Features;
        Offer("Cancel");
        Offer("Insert", () => ConnectedFixture.SetCurrent(view.Controller, writer with { Epoch = writer.Epoch + 1 }));
        Offer("Insert", () => ConnectedFixture.SetCurrent(view.Controller, writer with { Id = Guid.NewGuid() }));
        Offer("Insert", () =>
        {
            apply(original.With(DesktopFeature.Recipes, false));
            apply(original);
        });
        if (writes.Count != 0) throw new InvalidOperationException("A declined or outdated recipe wrote terminal input.");
        Offer("Insert");
        if (writes.Count != 1 || writes[0].Target != view.Controller.ActiveWriter || writes[0].Text != command)
            throw new InvalidOperationException("Only the reviewed text, without Enter, belongs in the original writer.");

        SessionRecipe Review(bool offer)
        {
            var pending = new RecipeDialog(window.Dialogs, source, [new("cmd", null, "CMD")], false,
                () => throw new InvalidOperationException()).ReviewAsync();
            VisualConsistencyChecks.Flush(window);
            var choice = Shown<CheckBox>().Single();
            if (choice.IsChecked != false) throw new InvalidOperationException("Recipe command defaulted to replay.");
            choice.IsChecked = offer;
            Click("Start session");
            WaitUntil(() => pending.IsCompleted || Shown<TextBlock>().Any(x => x.Name == "RecipeError" && x.IsVisible),
                "Recipe review did not finish.");
            if (!pending.IsCompleted) throw new InvalidOperationException(Shown<TextBlock>().Single(x => x.Name == "RecipeError").Text);
            return pending.GetAwaiter().GetResult() ?? throw new InvalidOperationException("No approved recipe.");
        }

        void Offer(string action, Action? beforeClick = null)
        {
            ConnectedFixture.SetCurrent(view.Controller, writer);
            started.Clear();
            var pending = launcher.LaunchAsync(approved, window.Options.Features.Capture(DesktopFeature.Recipes));
            WaitUntil(() => dialogs.IsOpen || pending.IsCompleted, "No command decision after partial recipe launch.");
            VisualConsistencyChecks.Flush(window);
            if (!started.SequenceEqual([first.Id]) || !window.Notices.History.Any(notice =>
                notice.Severity == NoticeSeverity.Warning && notice.Text == "Started 1 of 2 recipe panes."))
                throw new InvalidOperationException("The partial launch must identify one started pane.");
            if (dialogs.Title != $"Insert into cmd · PID {writer.ProcessId}?" ||
                !Shown<TextBlock>().Any(block => block.Text?.Contains(command) == true) ||
                Shown<Button>().Any(button => button.IsDefault))
                throw new InvalidOperationException("The command and destination must be reviewed before insertion.");
            beforeClick?.Invoke();
            Click(action);
            Wait(pending);
        }

        IEnumerable<T> Shown<T>() where T : Control => dialogs.Surface?.GetVisualDescendants().OfType<T>() ?? [];
        void Click(string label) => Shown<Button>().Single(button => Equals(button.Content, label))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
}
