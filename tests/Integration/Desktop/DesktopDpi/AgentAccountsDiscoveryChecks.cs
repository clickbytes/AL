using AL.Agents;
using AL.Desktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using static AgentAccountsPageDriver;

/// <summary>The accounts that the page finds on the computer, later and on first use.</summary>
internal static class AgentAccountsDiscoveryChecks
{
    // Leaves the page as it was: the found account is added by keyboard and detached again.
    internal static void CheckDiscovery(TerminalWindow window, AgentAccountsView page)
    {
        var before = Rows(page).Length;
        if (!Texts(page).Any(text => text.StartsWith("Codex · Not found on PATH", StringComparison.Ordinal)) ||
            !Texts(page).Any(text => text.EndsWith("· also used outside AL", StringComparison.Ordinal)))
            throw new InvalidOperationException("The page does not describe what was found.");
        Find<Button>(page, "AgentFoundAdd").Focus(NavigationMethod.Tab);
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => Rows(page).Length == before + 1 && Focused(window)?.Name?.StartsWith("AgentMain_") == true,
            "Adding a found account by keyboard did not add and focus it.");
        var added = Rows(page).Single(row => row.Row.Profile.Name == "Offered");
        if (page.GetVisualDescendants().OfType<Button>().Any(button => button.Name == "AgentFoundAdd"))
            throw new InvalidOperationException("An added account is still offered.");
        new AgentProfileStore(AgentProfileLocation.Resolve()).Remove(added.Row.Profile);
        Click(window, Find<Button>(page, "AgentReload"));
        Wait(window, () => Rows(page).Length == before && State(Rows(page)[1]) == "Not signed in" &&
            page.GetVisualDescendants().OfType<Button>().Any(button => button.Name == "AgentFoundAdd"),
            "A detached account is not offered again.");

        Click(window, Find<Button>(page, "AgentNew"));
        var folder = Find<TextBox>(page, "AgentFormFolder");
        var agent = Find<ComboBox>(page, "AgentFormAgent");
        if (!folder.Text!.EndsWith(@".al\accounts\claude", StringComparison.Ordinal))
            throw new InvalidOperationException("No parent folder is suggested: " + folder.Text);
        agent.SelectedIndex = 1;
        if (!folder.Text.EndsWith(@".al\accounts\codex", StringComparison.Ordinal))
            throw new InvalidOperationException("The suggestion does not follow the agent: " + folder.Text);
        folder.Text = @"D:\Mine";
        agent.SelectedIndex = 0;
        if (folder.Text != @"D:\Mine") throw new InvalidOperationException("A typed folder was replaced.");
        Click(window, Find<Button>(page, "AgentFormCancel"));
        Click(window, Find<Button>(page, "AgentAttach"));
        if (!string.IsNullOrEmpty(folder.Text)) throw new InvalidOperationException("Attach must not suggest a folder.");
        Click(window, Find<Button>(page, "AgentFormCancel"));
    }

    // Someone who opens the page for the first time sees the existing accounts without scrolling.
    internal static void CheckFirstUse(TerminalWindow window, AgentAccountsView page, string root)
    {
        FoundAgentAccount[] accounts = [.. from adapter in AgentCatalog.BuiltIn.Adapters
            from name in new[] { "Default", "Personal", "Work" }
            select new FoundAgentAccount(adapter.Id, Directory.CreateDirectory(Path.Combine(root, "first", adapter.Id + "-" + name)).FullName,
                name, name == "Default")];
        FirstUse = known => new([.. accounts.Where(account =>
            known.All(profile => ((ConfigDirectoryAccount)profile.Account).Directory != account.Directory))], []);
        window.Width = 1000;
        window.Height = 640;
        Click(window, Find<Button>(page, "AgentReload"));
        Button[] Offers() => [.. page.GetVisualDescendants().OfType<Button>().Where(button => button.Name == "AgentFoundAdd")];
        Wait(window, () => Rows(page).Length == 0 && Offers().Length == accounts.Length, "First use does not offer the accounts.");
        var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().Single(view => view.Name == "SettingsScroll");
        scroll.Offset = default;
        Flush(window);
        foreach (var theme in new[] { TerminalTheme.All.Single(item => item.Name == "Paper"), TerminalTheme.Carbon })
        {
            VisualConsistencyChecks.SetTheme(window, theme);
            Flush(window);
            VisualConsistencyChecks.Capture(window, theme, 1, "agents-first-use");
        }
        if (Offers().Any(button => button.TranslatePoint(new(0, button.Bounds.Height), scroll)!.Value.Y > scroll.Viewport.Height))
            throw new InvalidOperationException("Found accounts need scrolling on first use.");
        if (Find<TextBox>(page, "AgentFormName").IsEffectivelyVisible)
            throw new InvalidOperationException("The form must stay closed until it is asked for.");

        // One folder disappears before Add all: the earlier accounts stay and the reason is shown.
        Directory.Delete(accounts[4].Directory);
        var all = Find<Button>(page, "AgentFoundAddAll");
        all.Focus(NavigationMethod.Tab);
        Press(window, Key.Enter, PhysicalKey.Enter);
        var error = Find<TextBlock>(page, "AgentFoundError");
        Wait(window, () => error.IsEffectivelyVisible, "A failed Add all showed no reason.");
        if (Rows(page).Length != 4 || Offers().Length != 2) throw new InvalidOperationException("Add all lost accounts or offers.");
        Directory.CreateDirectory(accounts[4].Directory);
        Click(window, all);
        Wait(window, () => Rows(page).Length == accounts.Length && Offers().Length == 0 && !error.IsVisible && !all.IsVisible &&
            Focused(window)?.Name?.StartsWith("AgentMain_") == true, "Add all did not add the rest and focus it.");
        VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "agents-all-added");
    }
}
