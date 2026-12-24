using AL.Desktop;
using AL.Workspaces;

internal static class BudgetDraftChecks
{
    internal static void Run()
    {
        var shown = Guid.NewGuid();
        var hidden = Guid.NewGuid();
        var saved = new WorkspaceBudget("Project", 500, new Dictionary<Guid, int> { [shown] = 100, [hidden] = 200 });
        BudgetDraft Draft(string limit) => new("Project", "5", new() { [shown] = limit });

        // The saved limit of a screen that the editor does not show is no edit.
        var selection = new BudgetSelection();
        var session = Guid.NewGuid();
        selection.Remember(session, saved, Draft("1"));
        if (!Draft("1").Matches(saved) || selection.Dirty(session))
            throw new InvalidOperationException("A hidden screen limit counted as an unsaved edit.");
        foreach (var edit in new[] { "2", "" })
            if (Draft(edit).Matches(saved))
                throw new InvalidOperationException($"The edit '{edit}' of a screen limit was lost.");
        if (Draft("1").Matches(saved with { Screens = new Dictionary<Guid, int>() }))
            throw new InvalidOperationException("A new screen limit was lost.");

        var parsed = Draft("3").Parse(saved, [shown]);
        if (parsed.Screens[shown] != 300 || parsed.Screens[hidden] != 200)
            throw new InvalidOperationException("Saving dropped the limit of a hidden screen.");
        Console.WriteLine("PASS budget draft: hidden screen limits are kept and are no unsaved edit");
    }
}
