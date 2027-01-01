using AL.Desktop;
using AL.Workspaces;

internal static class SessionPartsChecks
{
    internal static async Task RunAsync()
    {
        await using var host = new SessionController();
        Projects(host);
        Catalog(host);
        ConfirmedScreens(host);
    }

    private static void Projects(SessionController host)
    {
        var own = new StandInWindow(host);
        var other = new StandInWindow(host);
        var redraw = new StandInRedraw();
        var cpu = 0;
        var membership = new ProjectMembership(own, redraw, () => cpu++);
        var project = new WorkspaceProject(Guid.NewGuid(), "Build", 400);
        WorkspaceProjectCatalog changed = new([project], new Dictionary<Guid, Guid> { [own.Workspace.Id] = project.Id });
        var revision = membership.Revision;
        membership.Changed(changed);
        var folders = new Dictionary<Guid, string> { [project.Id] = "first" };
        membership.Loaded(revision, new([], new Dictionary<Guid, Guid>()), folders);
        Check(membership.Folders[project.Id] == "first", "a catalog update does not discard the initial folders");
        Check(membership.ProjectFor(own.Workspace.Id) == project && membership.ProjectFor(other.Workspace.Id) is null,
            "a stale load cannot revert a membership change");
        Check(cpu == 1 && redraw.Asked.SequenceEqual(["overview"]), "apply the changed CPU default once");
        membership.Changed(changed);
        Check(cpu == 1, "an unchanged default does not refresh CPU policy");
        OverviewNode Node(IOpenWindow owner) => new(owner, Guid.Empty, null, "S", "", false, 1);
        var rows = membership.GroupExplorerProjects([Node(other), Node(own)]);
        Check(rows.Count == 3 && rows[0].ProjectId == project.Id && rows[1].Owner == own && rows[1].Grouped &&
            rows[2].Owner == other && !rows[2].Grouped, "group member sessions only");
        revision = membership.Revision;
        membership.FoldersChanged(new Dictionary<Guid, string> { [project.Id] = "second" });
        membership.Loaded(revision, changed, folders);
        Check(membership.Folders[project.Id] == "second", "a late read does not overwrite a saved folder");
        using var closing = own.Phases.Enter(WindowPhase.Closing, reason => throw new InvalidOperationException(reason));
        closing!.Commit();
        membership.Changed(new([], new Dictionary<Guid, Guid>()));
        Check(membership.ProjectFor(own.Workspace.Id) == project, "a closing window ignores updates");
    }

    private static void Catalog(SessionController host)
    {
        var own = new StandInWindow(host);
        var hidden = new StandInWindow(host);
        var visible = new StandInWindow(host);
        var all = new List<IOpenWindow> { visible, hidden, own };
        var catalog = new CatalogWindows(own, () => all);
        Check(catalog.Find(hidden.Workspace.Id) is null, "an empty target is not a session holder");
        hidden.Add(Guid.NewGuid());
        Check(catalog.Find(hidden.Workspace.Id) == hidden, "a hidden tab still owns a live session");
        using (hidden.Phases.Enter(WindowPhase.RestoringLayout, reason => throw new InvalidOperationException(reason)))
            Check(catalog.Find(hidden.Workspace.Id) is null, "skip a layout being restored");
        using var closing = hidden.Phases.Enter(WindowPhase.Closing, reason => throw new InvalidOperationException(reason));
        closing!.Commit();
        Check(catalog.Find(hidden.Workspace.Id) is null, "skip a closing target");
        own.Add(Guid.NewGuid());
        all.Clear();
        Check(catalog.Holder(own.Workspace.Id) == own, "prefer the local session while saving its layout");
    }

    private static void ConfirmedScreens(SessionController host)
    {
        var window = new StandInWindow(host);
        var (screen, _) = window.Add(Guid.NewGuid());
        var generation = Guid.NewGuid();
        bool Allowed(Guid id, Guid host, bool connected = true) =>
            SessionRecoveryGroup.IsAvailable(window, id, generation, connected, host);
        Check(Allowed(screen, generation), "a confirmed screen remains available");
        Check(!Allowed(screen, generation, false), "do not start after losing the host");
        Check(!Allowed(screen, Guid.NewGuid()), "a new host requires new confirmation");
        Check(!Allowed(Guid.NewGuid(), generation), "a removed screen cannot receive a new terminal");
        using (window.Phases.Enter(WindowPhase.RestoringLayout, reason => throw new InvalidOperationException(reason)))
            Check(!Allowed(screen, generation), "do not start while replacing this layout");
        using var closing = window.Phases.Enter(WindowPhase.Closing, reason => throw new InvalidOperationException(reason));
        closing!.Commit();
        Check(!Allowed(screen, generation), "do not start after closing the target");
    }

    private static void Check(bool holds, string message)
    {
        if (!holds) throw new InvalidOperationException("Session parts: " + message);
    }
}
