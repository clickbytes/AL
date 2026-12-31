using AL.Workspaces;

namespace AL.Desktop;

internal sealed record RecipePane(string Folder, string? Command, int? Cpu);
internal sealed record RecipeEdit(string Shell, Guid? Account, string Folder, string? Command);

/// <summary>Template identities are private to the recipe. A launch always creates another set.</summary>
internal sealed record SessionRecipe(string Name, string Project, WorkspaceWindowSnapshot[] Windows,
    Dictionary<Guid, RecipePane> Panes, int? SessionCpu, Dictionary<Guid, int> Screens)
{
    internal IEnumerable<WorkspaceTabSnapshot> Tabs => Windows.SelectMany(w => w.Tabs);
    internal IEnumerable<WorkspacePaneSnapshot> Leaves => Tabs.SelectMany(t => t.Root.EnumeratePanes());

    internal static SessionRecipe Capture(WorkspaceSnapshot snapshot, string project, WorkspaceBudget limits,
        IReadOnlyDictionary<Guid, string> folders)
    {
        var panes = new Dictionary<Guid, RecipePane>();
        var screens = new Dictionary<Guid, int>();
        var windows = RecipeLayout.Fresh(snapshot.Windows, (pane, id) =>
        {
            int? cpu = pane.Session is { } link && limits.Terminals.TryGetValue(link, out var value) ? value : null;
            panes.Add(id, new(folders.GetValueOrDefault(pane.Id) ?? ".", null, cpu));
        }, (tab, id) =>
        {
            if (limits.Screens.TryGetValue(tab.Id, out var cpu)) screens.Add(id, cpu);
        });
        return new("", project, windows, panes, limits.SessionCpu, screens);
    }

    internal SessionRecipe Edit(string name, string root, IReadOnlyDictionary<Guid, RecipeEdit> edits)
    {
        var windows = RecipeLayout.Edit(Windows, pane =>
        {
            var edit = edits[pane.Id];
            return pane with { ProfileId = edit.Shell, AgentProfileId = edit.Account };
        });
        var project = RecipePaths.Existing(root, ".");
        var panes = Panes.ToDictionary(kv => kv.Key, kv =>
        {
            var edit = edits[kv.Key];
            var resolved = RecipePaths.Existing(project, edit.Folder);
            return kv.Value with { Folder = RecipePaths.Relative(project, resolved), Command = edit.Command };
        });
        var result = this with { Name = name.Trim(), Project = project, Windows = windows, Panes = panes };
        result.Validate();
        return result;
    }

    internal SessionRecipe Fresh()
    {
        Validate();
        var panes = new Dictionary<Guid, RecipePane>();
        var screens = new Dictionary<Guid, int>();
        var windows = RecipeLayout.Fresh(Windows, (pane, id) => panes.Add(id, Panes[pane.Id]), (tab, id) =>
        {
            if (Screens.TryGetValue(tab.Id, out var cpu)) screens.Add(id, cpu);
        });
        return this with { Windows = windows, Panes = panes, Screens = screens };
    }

    internal WorkspaceSnapshot Snapshot(Guid workspace) => new(new(Guid.NewGuid(), workspace, DateTimeOffset.UtcNow,
        null, WorkspaceSnapshotKind.Automatic, WorkspaceSnapshot.CurrentSchemaVersion), Windows);

    internal void Validate()
    {
        static bool Invalid(string value) => value.Any(c => char.IsControl(c) ||
            char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.Format or
                System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator);
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > WorkspaceSnapshot.MaximumNameLength || Invalid(Name) ||
            string.IsNullOrWhiteSpace(Project) || RecipePaths.Resolve(Project, ".") is null ||
            Panes is null || Screens is null || SessionCpu is < 1 or > 10000)
            throw new InvalidDataException("Invalid recipe settings.");
        // The regular snapshot validator checks layout depth, unique IDs, sizes, active panes and screen membership.
        WorkspaceRestorePlanner.Plan(Snapshot(Guid.NewGuid()), WindowRestorePlanner.SnapshotProfiles,
            TerminalTheme.All.Select(theme => theme.Name).ToHashSet(), null);
        if (Panes.Count == 0 || Panes.Count != Leaves.Count() ||
            Screens.Any(pair => pair.Value is < 1 or > 10000 || !Tabs.Any(t => t.Id == pair.Key)))
            throw new InvalidDataException("Invalid recipe layout.");
        foreach (var pane in Leaves)
        {
            if (pane.Session is not null || pane.WorkingDirectoryId is not null ||
                pane.ConnectionProfileId is not null || pane.ConnectionDestination is not null ||
                !Panes.TryGetValue(pane.Id, out var settings) || settings is null ||
                RecipePaths.Resolve(Project, settings.Folder) is null || settings.Cpu is < 1 or > 10000 ||
                settings.Command is { } command && (command.Length is 0 or > 1024 || Invalid(command) ||
                    pane.ProfileId == "generic" || pane.AgentProfileId.HasValue))
                throw new InvalidDataException("Invalid pane. Enter one line only for a shell without an agent account.");
        }
    }
}
