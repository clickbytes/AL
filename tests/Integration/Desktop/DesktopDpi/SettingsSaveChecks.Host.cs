using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Threading;

internal static partial class SettingsSaveChecks
{
    private static void CheckMalformedDomains(DesktopPreferencesStore store)
    {
        using var host = new SubstituteSessionHost { MalformedDomains = true };
        using var page = new Page(new TerminalWindow(diagnostic: true));
        host.Serve(page.Window.Controller);
        SubstituteSessionHost.Wait(page.Window.Controller.StartAsync());
        page.Open("sessions");
        var note = page.Find<TextBlock>("SettingsAdmissionDomainStatus");
        SubstituteSessionHost.WaitUntil(() => note.Text?.StartsWith("Could not read group limits.") == true,
            "A malformed reply is not reported.");
        // Each later refresh shows the same answer and reads nothing by itself.
        for (var i = 0; i < 3; i++) typeof(TerminalWindow).GetMethod("RefreshSettingsChoices", Members)!.Invoke(page.Window, null);
        page.Flush();
        host.MalformedDomains = false;
        page.Open("sessions");
        var domains = page.Find<ComboBox>("SettingsAdmissionDomain");
        SubstituteSessionHost.WaitUntil(() => domains.Items.Count == 2, "Opening the page does not read again.");
    }

    private static void CheckHostLists(DesktopPreferencesStore store)
    {
        using var host = new SubstituteSessionHost { Shells = ["pwsh", "cmd"] };
        using var first = new Page(new TerminalWindow(diagnostic: true));
        using var second = new Page(new TerminalWindow(diagnostic: true));
        first.Open("sessions");
        var shells = first.Find<ComboBox>("SettingsDefaultShell");
        var domains = first.Find<ComboBox>("SettingsAdmissionDomain");
        foreach (var (list, shown) in new[] { (shells, "Automatic"), (domains, "Standard (up to 8 terminals)") })
            Require(!list.IsEffectivelyEnabled && (string)list.SelectedItem! == shown &&
                first.Find<TextBlock>(list.Name + "Status") is { IsEffectivelyVisible: true, Text: "Connect to the session host to choose." } &&
                first.Find<Button>(list.Name + "Reconnect").IsEffectivelyVisible, $"{list.Name} without the host");
        Require(!first.Find<Button>("SettingsDomainLimits").IsEffectivelyEnabled, "domain limits need the host");

        foreach (var window in new[] { first.Window, second.Window })
        {
            host.Serve(window.Controller);
            SubstituteSessionHost.Wait(window.Controller.StartAsync());
            typeof(TerminalWindow).GetMethod("Refresh", Members)!.Invoke(window, null);
        }
        SubstituteSessionHost.WaitUntil(() => domains.Items.Count == 2, "The domains were not read.");
        first.Flush();
        Require(shells.IsEffectivelyEnabled && domains.IsEffectivelyEnabled &&
            first.Find<Button>("SettingsDomainLimits").IsEffectivelyEnabled &&
            !first.Find<Button>(shells.Name + "Reconnect").IsVisible &&
            shells.Items.Cast<string>().SequenceEqual(["Automatic (PowerShell 7)", "PowerShell 7", "Command Prompt"]) &&
            domains.Items.Cast<string>().SequenceEqual(["Standard (up to 8 terminals)", "Small (up to 4 terminals)"]),
            "the lists offer what the host has");
        shells.BringIntoView();
        first.Flush();
        VisualConsistencyChecks.Capture(first.Window, TerminalTheme.Carbon, 1, "settings-host-lists");

        using (Lock()) shells.SelectedIndex = 2;
        first.Flush();
        Require(shells.SelectedIndex == 0 && store.Read().Preferences.Shell is null &&
            first.Window.Notices.History[0] is { Text: CannotSave, Severity: NoticeSeverity.Failure },
            "a failed save selects the stored shell");
        var panes = new PaneWorkspaceWindow(null, null);
        host.Serve((SessionController)typeof(PaneWorkspaceWindow).GetField("directory", Members)!
            .GetValue(panes)!);
        panes.Show();
        first.Select("SettingsDefaultShell", 2);
        first.Select("SettingsAdmissionDomain", 1);
        object? OfPanes(string field) => typeof(PaneWorkspaceWindow).GetField(field, Members)!.GetValue(panes);
        Require((string?)OfPanes("defaultShell") == "cmd" && (string?)OfPanes("domain") == "background",
            "the pane window uses them too");
        panes.Close();
        Dispatcher.UIThread.RunJobs();
        Require(store.Read().Preferences is { Shell: "cmd", Domain: "background" }, "the lists save at once");
        foreach (var window in new[] { first.Window, second.Window })
            Require((string?)Value(window, "defaultShell") == "cmd" && (string?)Value(window, "preferredDomain") == "background",
                "the next terminal of every window uses them");

        // A stored value that the host does not offer stays visible.
        store.Update(current => current with { Shell = "wsl" });
        using var third = new Page(new TerminalWindow(diagnostic: true));
        third.Open("sessions");
        Require((string)third.Find<ComboBox>("SettingsDefaultShell").SelectedItem! == "WSL", "stored shell without a host");
        store.Update(_ => DesktopPreferences.Default);
    }
}
