using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Start only the reviewed panes. Offer commands separately after the new layout is saved.</summary>
internal sealed class RecipeLauncher(IActivity activity,
    Func<WorkspaceContext, WorkspaceSnapshot, Func<bool>, Task<RecipeDestination[]>> open,
    Func<Exception, bool> expected)
{
    internal async Task LaunchAsync(SessionRecipe recipe, Func<bool> allowed)
    {
        if (!allowed()) return;
        var context = WorkspaceContext.Create();
        context.DisplayName = recipe.Name;
        var snapshot = recipe.Snapshot(context.Id);
        RecipeDestination[] windows;
        using (activity.Begin("Opening recipe…"))
            windows = await open(context, snapshot, () => !allowed());
        var terminals = new Dictionary<WorkspaceSessionLink, int>();
        var offers = new List<Func<Task>>();
        var started = 0;
        var index = 0;
        foreach (var pane in recipe.Leaves)
        {
            if (!allowed()) break;
            index++;
            var window = windows.FirstOrDefault(w => !w.Life.Ending && w.Binding(pane.Id) is not null);
            if (window is null) continue;
            using var starting = window.Activity.Begin($"Recipe pane {index} of {recipe.Panes.Count}…");
            var settings = recipe.Panes[pane.Id];
            try
            {
                var folder = await Task.Run(() => RecipePaths.Existing(recipe.Project, settings.Folder));
                if (!allowed()) break;
                if (!await window.Start.OpenAsync(pane, folder) || window.Life.Ending ||
                    !window.Panes.Views.TryGetValue(pane.Id, out var view) ||
                    view.Controller.Current is not { Exited: false } session) continue;
                started++;
                if (settings.Cpu is { } cpu) terminals[new(view.Controller.Generation, session.Id)] = cpu;
                if (settings.Command is { } command && view.Controller.ActiveWriter is { } writer)
                    offers.Add(() => window.Offer.OfferAsync(pane, view, folder, command,
                        () => allowed() && view.Controller.ActiveWriter == writer));
            }
            catch (Exception failure) when (expected(failure))
            {
                if (!window.Life.Ending) window.Notices.Refuse($"Could not open recipe pane {index}. {failure.Message}");
            }
        }
        if (windows.FirstOrDefault(w => !w.Life.Ending) is not { } target) return;
        if (target.Snapshot() is { } current)
            await context.SaveAsync(current);
        if (recipe.SessionCpu.HasValue || recipe.Screens.Count > 0 || terminals.Count > 0)
        {
            var policy = new WorkspaceBudget("", recipe.SessionCpu, recipe.Screens) { Terminals = terminals };
            await Task.Run(() => WorkspaceStorage.Budgets().Save(context.Id, policy, context.DisplayName));
            foreach (var window in windows) window.InvalidateCpu();
            await target.ReconcileCpu();
        }
        if (!target.Life.Ending)
            target.Notices.Post($"Started {started} of {recipe.Panes.Count} recipe panes.",
                started == recipe.Panes.Count ? NoticeSeverity.Success : NoticeSeverity.Warning);
        foreach (var offer in offers) await offer();
    }
}
