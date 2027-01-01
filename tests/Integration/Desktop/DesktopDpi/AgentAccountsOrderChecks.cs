using AL.Agents;
using AL.Desktop;
using Avalonia.Controls;
using static AgentAccountsPageDriver;

/// <summary>The default account and the order of the accounts, also when another window changed it.</summary>
internal static class AgentAccountsOrderChecks
{
    // The first account of an agent is the default one. Leaves the order as it was.
    internal static void CheckOrder(TerminalWindow window, AgentAccountsView page)
    {
        var first = Rows(page)[0];
        var second = Rows(page)[1];
        string[] Saved() => [.. new AgentProfileStore(AgentProfileLocation.Resolve()).List().Select(profile => profile.Name)];
        var before = Saved();
        bool IsDefault(AgentAccountRowView row) => Part<TextBlock>(row, "AgentDescription_").Text!
            .EndsWith("Default for " + row.Row.AgentName, StringComparison.Ordinal);
        if (!IsDefault(first) || IsDefault(second)) throw new InvalidOperationException("The default is not the first account.");
        ChooseByKeyboard(window, second, "AgentMenuMakeDefault");
        Wait(window, () => Rows(page)[0] == second && IsDefault(second) && !IsDefault(first) &&
            Part<Button>(second, "AgentMore_").IsFocused, "Make default did not move the account and keep the focus.");
        if (Saved()[0] != second.Row.Profile.Name) throw new InvalidOperationException("The default is not saved.");
        ChooseByKeyboard(window, second, "AgentMenuMoveDown");
        Wait(window, () => Rows(page)[0] == first && IsDefault(first), "Move down did not move the account.");
        ChooseByKeyboard(window, second, "AgentMenuMoveUp");
        Wait(window, () => Rows(page)[0] == second, "Move up did not move the account.");
        ChooseByKeyboard(window, first, "AgentMenuMakeDefault");
        Wait(window, () => Rows(page)[0] == first && Saved().SequenceEqual(before), "The order was not restored.");

        // Another window moves the account back behind this page, which still shows it second.
        var store = new AgentProfileStore(AgentProfileLocation.Resolve());
        var third = store.Attach("Third", second.Row.Profile.AdapterId,
            Directory.CreateDirectory(Path.Combine(first.Row.Folder, "third")).FullName);
        store.Move(second.Row.Profile, int.MaxValue);
        Choose(window, second, "AgentMenuMakeDefault");
        Wait(window, () => Rows(page).Length == 4 && Saved()[0] == second.Row.Profile.Name && Rows(page)[0] == second,
            "Make default must make the account the first, whatever order the page showed: " + string.Join(", ", Saved()));
        store.Remove(third);
        ChooseByKeyboard(window, first, "AgentMenuMakeDefault");
        Wait(window, () => Rows(page).Length == 3 && Rows(page)[0] == first && Saved().SequenceEqual(before),
            "The order was not restored.");
    }
}
