namespace AL.Desktop;

/// <summary>What the commands of the sessions run.</summary>
internal sealed record SessionActions
{
    internal required Func<Task> Browse { get; init; }
    internal required Func<Task> Rename { get; init; }

    /// <summary>The sessions that a window shows; each of them has "Go to session" instead.</summary>
    internal required Func<IReadOnlySet<Guid>> Shown { get; init; }

    internal required Func<IEnumerable<(Guid Id, string Name)>> Saved { get; init; }
    internal required Func<Guid, Task> OpenSaved { get; init; }
    internal required Func<bool> CanCreate { get; init; }
    internal required Func<Task> Create { get; init; }
    internal required Action<string> Refuse { get; init; }
    internal required Func<bool> Available { get; init; }

    /// <summary>The commands that agents and others contribute, for a view and its target check.</summary>
    internal required Func<Guid?, Func<string?>, IEnumerable<WorkspaceCommand>> Contributed { get; init; }

    internal required Func<Task> AddAccount { get; init; }
    internal required Func<Task> ManageAccounts { get; init; }
    internal required Func<Task> SaveLayout { get; init; }
    internal required Func<Task> Recover { get; init; }
    internal required Func<Task> RecoverySettings { get; init; }
    internal required Func<Task> RestoreLayout { get; init; }
}

/// <summary>Opening, saving and restoring sessions, and starting agents in them.</summary>
internal sealed class SessionsCommandSource(SessionActions actions)
{
    internal IEnumerable<WorkspaceCommand> Catalog(CommandContext context)
    {
        foreach (var action in SessionPalette.Catalog(actions.Browse, actions.Rename))
            yield return action.Id == "session.rename" ? action with { Target = context.SessionLabel } : action;
        var shown = actions.Shown();
        foreach (var action in SessionPalette.Saved(
            actions.Saved().Where(session => !shown.Contains(session.Id)), actions.OpenSaved))
            yield return action;
    }

    internal IEnumerable<WorkspaceCommand> New(CommandContext context)
    {
        yield return new WorkspaceCommand("New session…", "", Create, Category: PaletteCategory.Session,
                Id: WorkspaceActionIds.NewSession)
            .Blocked(actions.CanCreate() ? null : context.State.Host ?? "A new terminal cannot be started now.");
    }

    // A window can start to open a session before the command runs.
    private Task Create()
    {
        if (actions.CanCreate()) return actions.Create();
        actions.Refuse("A new session cannot be created now. Try again.");
        return Task.CompletedTask;
    }

    internal IEnumerable<WorkspaceCommand> Contributed(CommandContext context) => actions.Contributed(context.View,
        () => actions.Available() ? context.TargetBlocker() : ContributedCommands.Unavailable);

    internal IEnumerable<WorkspaceCommand> Accounts(CommandContext context)
    {
        yield return new(AccountMenu.AddLabel, "", actions.AddAccount, "new agent login",
            PaletteCategory.Session, Id: "agents.add");
        yield return new(AccountMenu.ManageLabel, "", actions.ManageAccounts, "agent sign in", PaletteCategory.App,
            Id: "agents.manage");
    }

    internal IEnumerable<WorkspaceCommand> Recovery(CommandContext context)
    {
        foreach (var action in WorkspacePalette.Recovery(actions.SaveLayout, actions.Recover, actions.RecoverySettings))
            yield return action.Id == "layout.save"
                ? action.Blocked(context.State.HasTerminal ? null : CommandAvailability.NoTerminal) : action;
    }

    internal IEnumerable<WorkspaceCommand> Layouts(CommandContext context)
    {
        yield return new("Restore a layout…", "", actions.RestoreLayout, "open saved workspace layout resume",
            PaletteCategory.Session, Id: "layout.restore");
    }
}
