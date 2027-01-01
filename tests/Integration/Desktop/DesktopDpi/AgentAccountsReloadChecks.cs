using AL.Desktop;
using Avalonia.Controls;
using Avalonia.VisualTree;
using static AgentAccountsPageDriver;

/// <summary>When the page reads the accounts again: after it was hidden and after a damaged file.</summary>
internal static class AgentAccountsReloadChecks
{
    internal static void CheckHiddenPage(TerminalWindow window, AgentAccountsView page)
    {
        var settings = window.GetVisualDescendants().OfType<SettingsView>().Single();
        // A check that is still on its way would be counted as one of the reload.
        Wait(window, () => page.ChecksIdle, "The earlier checks did not end.");
        var pending = AgentStandIns.Held = [];
        int Started() { lock (pending) return pending.Count; }
        Click(window, Find<Button>(page, "AgentReload"));
        Wait(window, () => Started() == 2, "Reload must start two checks.");
        settings.NavigateTo(new("appearance"));
        Flush(window);
        Wait(window, () => pending.Take(2).All(token => token.IsCancellationRequested),
            "Leaving the accounts page did not cancel the checks.");
        Thread.Sleep(100);
        Flush(window);
        if (Started() != 2) throw new InvalidOperationException("A hidden page started a check.");
        AgentStandIns.Held = null;
        settings.NavigateTo(new("agents"));
        Wait(window, () => State(Rows(page)[0]) == "Signed in" && State(Rows(page)[1]) == "Not signed in",
            "Showing the page again did not check.");
    }

    internal static void CheckUnusableFile(Window window, string file)
    {
        var page = window.GetVisualDescendants().OfType<AgentAccountsView>().Single();
        var valid = File.ReadAllText(file);
        File.WriteAllText(file, "{");
        var problem = Find<TextBlock>(page, "AgentAccountProblem");
        Click(window, Find<Button>(page, "AgentReload"));
        Wait(window, () => problem.IsEffectivelyVisible, "A damaged file showed no reason.");
        if (Find<Button>(page, "AgentAttach").IsEffectivelyEnabled || Find<Button>(page, "AgentNew").IsEffectivelyEnabled ||
            !Find<Button>(page, "AgentReload").IsEffectivelyEnabled || Rows(page).Length != 0)
            throw new InvalidOperationException("A damaged file must disable the actions and offer a reload.");
        File.WriteAllText(file, valid);
        Click(window, Find<Button>(page, "AgentReload"));
        Wait(window, () => Rows(page).Length == 3 && !problem.IsVisible, "Reload after repair failed.");
    }
}
