using AL.Commands;
using AL.Desktop;
using AL.Workspaces;

internal static class SessionRecipeChecks
{
    internal static void Run()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Directory.CreateTempSubdirectory("al-recipe-");
        try
        {
            var project = root.CreateSubdirectory("Łódź 1").FullName;
            var other = root.CreateSubdirectory("Łódź 2").FullName;
            var child = Directory.CreateDirectory(Path.Combine(project, "Próba 1")).FullName;
            var moved = Directory.CreateDirectory(Path.Combine(other, "Próba 1")).FullName;
            Check(RecipePaths.Existing(other, RecipePaths.Relative(project, child)) == moved, "project substitution");
            Check(RecipePaths.Existing(other, ".") == other && RecipePaths.Relative(project, other) == other,
                "project root and fixed sibling");
            foreach (var path in new[] { @"..\escape", @"child\..\escape", @"\\host\share", @"C:relative", "a\nb", "NUL" })
                Check(RecipePaths.Resolve(project, path) is null, "unsafe path");
            Reject(() => RecipePaths.Existing(project, "missing"));
            var recipe = Create(project, child);
            CheckSaved(root.FullName, recipe);
            CheckLaunch(recipe, other, moved);
        }
        catch
        {
            Console.Error.WriteLine($"Recipe checks left data at {root.FullName}");
            throw;
        }
        root.Delete(recursive: true);
        Console.WriteLine("PASS session recipes, fresh identities, folder validation and command review");
    }

    private static SessionRecipe Create(string project, string child)
    {
        var link = new WorkspaceSessionLink(Guid.NewGuid(), Guid.NewGuid());
        var account = Guid.NewGuid();
        var shell = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd", "private", 15, link, "Build");
        var agent = new WorkspacePaneSnapshot(Guid.NewGuid(), "generic", AgentProfileId: account);
        var split = new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Horizontal, 40, shell, agent);
        var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), agent.Id, split, "Code");
        var window = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Normal, null, tab.Id,
            [tab], new WorkspaceScreenLeaf(tab.Id));
        var snapshot = new WorkspaceSnapshot(new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, null,
            WorkspaceSnapshotKind.Automatic, WorkspaceSnapshot.CurrentSchemaVersion), [window]);
        var limits = new WorkspaceBudget("", 7500, new Dictionary<Guid, int> { [tab.Id] = 4500 })
        {
            Terminals = new Dictionary<WorkspaceSessionLink, int> { [link] = 2200 }
        };
        var draft = SessionRecipe.Capture(snapshot, project, limits, new Dictionary<Guid, string> { [shell.Id] = child });
        var first = draft.Leaves.First();
        var second = draft.Leaves.Last();
        Check(first.Id != shell.Id && first.Session is null && first.WorkingDirectoryId is null &&
            second.AgentProfileId == account && draft.Panes[first.Id].Command is null, "no live identity or input");
        var choices = RecipeProfile.Choices(["cmd"], x => x, [], draft);
        Check(RecipeProfile.Match(choices, first) >= 0 && RecipeProfile.Match(choices, second) == -1, "no account fallback");
        var replacement = new AgentCommandProfile(Guid.NewGuid(), "codex", "Codex", "Work");
        var missing = RecipeProfile.Choices(["pwsh"], x => x, [replacement], draft);
        Check(RecipeProfile.Match(missing, first) == -1 && RecipeProfile.Match(missing, second) == -1,
            "neither another shell nor a replacement account with the same label is a match");
        var available = RecipeProfile.Choices(["cmd"], x => x, [new AgentCommandProfile(account, "codex", "Codex", "Work")], draft);
        Check(RecipeProfile.Match(available, second) >= 0, "agent resolved by ID");
        var edits = new Dictionary<Guid, RecipeEdit>
        {
            [first.Id] = new("cmd", null, child, "echo hello"),
            [second.Id] = new("generic", account, ".", null)
        };
        var recipe = draft.Edit("Próba", project, edits);
        edits[first.Id] = edits[first.Id] with { Command = "echo x\r\nexit" };
        Reject(() => draft.Edit("Unsafe", project, edits));
        edits[first.Id] = edits[first.Id] with { Command = null };
        edits[second.Id] = edits[second.Id] with { Command = "agent input" };
        Reject(() => draft.Edit("Unsafe", project, edits));
        return recipe;
    }

    private static void CheckSaved(string root, SessionRecipe recipe)
    {
        var store = new SessionRecipeStore(root);
        store.Save(recipe);
        Reject(() => store.Save(recipe));
        File.WriteAllBytes(Path.Combine(root, "bad.recipe"), []);
        var (items, unavailable) = store.List();
        Check(unavailable == 1 && items.Length == 1 && items[0].Name == "Próba" &&
            items[0].Panes[recipe.Leaves.First().Id].Command == "echo hello", "protected store round trip");
    }

    private static void CheckLaunch(SessionRecipe recipe, string other, string moved)
    {
        var declined = recipe.Edit("Another", other, recipe.Leaves.ToDictionary(p => p.Id, p =>
            new RecipeEdit(p.ProfileId, p.AgentProfileId, recipe.Panes[p.Id].Folder, null)));
        var fresh = declined.Fresh();
        var opens = 0;
        var allowed = false;
        var activity = new StandInActivity();
        var launcher = new RecipeLauncher(activity, (_, _, canceled) =>
        {
            opens++;
            Check(!canceled(), "the approved launch can open a window");
            allowed = false;
            Check(canceled(), "an opt-out cancels a pending restore");
            return Task.FromResult(Array.Empty<RecipeDestination>());
        }, _ => false);
        launcher.LaunchAsync(fresh, () => allowed).GetAwaiter().GetResult();
        Check(opens == 0 && activity.Begun.Count == 0, "expired recipe approval opens no session");
        allowed = true;
        launcher.LaunchAsync(fresh, () => allowed).GetAwaiter().GetResult();
        Check(opens == 1 && activity.Running == 0, "only the fresh launch ran and the activity ended");
        var tab = fresh.Tabs.Single();
        var pane = fresh.Leaves.First();
        Check(fresh.Windows[0].Id != recipe.Windows[0].Id && tab.Id != recipe.Tabs.Single().Id &&
            tab.Root.Id != recipe.Tabs.Single().Root.Id && tab.Root is WorkspaceSplitSnapshot { FirstPercent: 40 } &&
            fresh.Windows[0].ScreenLayout == new WorkspaceScreenLeaf(tab.Id) && tab.ActivePaneId == fresh.Leaves.Last().Id &&
            !fresh.Panes.Keys.Intersect(declined.Fresh().Panes.Keys).Any(), "independent windows, screens and panes");
        Check(fresh.SessionCpu == 7500 && fresh.Screens[tab.Id] == 4500 && fresh.Panes[pane.Id].Cpu == 2200,
            "CPU overrides remapped");
        Check(RecipePaths.Existing(fresh.Project, fresh.Panes[pane.Id].Folder) == moved &&
            fresh.Panes.Values.All(p => p.Command is null) && recipe.Panes.Values.Any(p => p.Command is not null),
            "decline without modifying saved commands");
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Recipe accepted invalid data.");
    }

    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException($"Session recipe: {reason}.");
    }
}
