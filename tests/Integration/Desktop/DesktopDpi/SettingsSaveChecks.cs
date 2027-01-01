using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>A setting is saved as soon as it is set and reaches every open window.</summary>
internal static class SettingsSaveChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private const string CannotSave = "Desktop preferences could not be saved. Existing settings are unchanged.";

    internal static void Run(Action<Window, double> setScaling)
    {
        var store = DesktopPreferencesStore.Open();
        var original = store.Read().Preferences;
        store.Update(_ => DesktopPreferences.Default);
        try
        {
            CheckFields(store);
            CheckTextFields(store);
            CheckReset(store);
            CheckPendingTextOnClose(store);
            CheckHostLists(store);
            CheckMalformedDomains(store);
            CheckOwnTheme(store, setScaling);
            CheckOwnThemeAfterRestart(store);
        }
        finally { store.Update(_ => original); }
        Console.WriteLine("PASS settings saved at once, in every open window, and restored after a failed save");
        Console.WriteLine("PASS text fields save on Enter or lost focus and say why a value is refused");
        Console.WriteLine("PASS default shell and limit group lists with and without the session host");
        Console.WriteLine("PASS a window theme of its own, also after the window state is restored");
    }

    // One field as a person sets it, what it stores, and what the controls of any window then show.
    private sealed record Field(string Name, string Page, Action<Page> Set, Func<DesktopPreferences, bool> Stored,
        Func<Page, bool> Shows);

    // What a saved field does in a terminal window, apart from its control.
    private static Func<TerminalWindow, DesktopPreferences, bool>? Effect(string field) => field switch
    {
        "theme" => (window, _) => window.Terminal.ColorTheme.Name == "Paper",
        "interface font" => (window, saved) => window.FontFamily.Name == saved.UiFamily,
        "terminal font" => (window, saved) => window.Terminal.EffectiveFamily == saved.TerminalFamily,
        "visual effects" => (window, _) => Appearance(window).ReducedEffects,
        "theme defaults" => (window, _) => Appearance(window) is { UiFamilyOverride: null, TerminalFamilyOverride: null },
        "text size" => (window, _) => window.Terminal.TerminalFontSize == 18,
        // The header readings leave the footer alone.
        "header resources" => (window, saved) => Footer(window) == saved.HiddenFooter,
        "FooterFolder" => (window, _) => Footer(window).HasFlag(FooterItems.Folder),
        "FooterGit" => (window, _) => Footer(window).HasFlag(FooterItems.Git),
        "FooterCpu" => (window, _) => !Footer(window).HasFlag(FooterItems.Cpu),
        "FooterMemory" => (window, _) => !Footer(window).HasFlag(FooterItems.Memory),
        "footer graphs" => (window, _) => ((PaneFooter)Value(window, "primaryFooter")!).ShowResourceGraphs,
        "taskbar flash" => (window, _) => !((IAgentWindow)window).FlashesForAgents,
        "Ctrl+wheel zoom" => (window, _) => !window.Terminal.CtrlWheelZoomEnabled,
        // TerminalHabitViewChecks covers what a terminal does with these.
        "copy on select" or "right-click paste" => null,
        // Read from the saved preferences when a terminal starts.
        "terminal limits" or "startup files" or "custom shell" => null,
        _ => throw new InvalidOperationException("No effect is checked for " + field)
    };

    // The same for a pane window, which has no Settings of its own.
    private static Func<PaneWorkspaceWindow, DesktopPreferences, bool>? PaneEffect(string field) => field switch
    {
        "theme" => (window, _) => window.DialogTheme.Name == "Paper" &&
            ((ISolidColorBrush)window.Background!).Color ==
                Color.Parse(TerminalTheme.All.Single(t => t.Name == "Paper").Background) &&
            Terminals(window).All(terminal => terminal.ColorTheme.Name == "Paper"),
        "interface font" => (window, saved) => window.FontFamily.Name == saved.UiFamily,
        "terminal font" => (window, saved) => Terminals(window).All(t => t.EffectiveFamily == saved.TerminalFamily),
        "text size" => (window, _) => Terminals(window).All(terminal => terminal.TerminalFontSize == 18),
        "taskbar flash" => (window, _) => !((IAgentWindow)window).FlashesForAgents,
        "Ctrl+wheel zoom" => (window, _) => Terminals(window).All(terminal => !terminal.CtrlWheelZoomEnabled),
        _ => null
    };

    private static ResolvedAppearance Appearance(TerminalWindow window) =>
        (ResolvedAppearance)Value(window, "currentAppearance")!;

    private static FooterItems Footer(TerminalWindow window) => (FooterItems)typeof(PaneFooter)
        .GetField("options", Members)!.GetValue(Value(window, "primaryFooter"))!;

    private static Dictionary<Guid, WorkspacePaneView> Panes(PaneWorkspaceWindow window) =>
        (Dictionary<Guid, WorkspacePaneView>)typeof(PaneWorkspaceWindow).GetField("panes", Members)!.GetValue(window)!;

    private static TerminalView[] Terminals(PaneWorkspaceWindow window)
    {
        var views = Panes(window);
        Require(views.Count > 0, "the pane window has no pane");
        return views.Values.Select(view => view.Terminal).ToArray();
    }

    private static IEnumerable<Field> Fields()
    {
        yield return new("theme", "appearance", page => page.Click("SettingsSwatchPaper"), p => p.Theme == "Paper",
            page => page.Find<Button>("SettingsSwatchPaper").BorderThickness.Left == 2 &&
                page.Window.Terminal.ColorTheme.Name == "Paper");
        yield return new("interface font", "appearance", page => page.Select("SettingsUiFamily", 1),
            p => p.UiFamily is not null, page => page.Find<ComboBox>("SettingsUiFamily").SelectedIndex == 1 &&
                page.Window.FontFamily.Name == (string)page.Find<ComboBox>("SettingsUiFamily").SelectedItem!);
        yield return new("terminal font", "appearance", page => page.Select("SettingsTerminalFamily", 1),
            p => p.TerminalFamily is not null, page => page.Find<ComboBox>("SettingsTerminalFamily").SelectedIndex == 1);
        yield return new("visual effects", "appearance", page => page.Select("SettingsReducedEffects", 1),
            p => p.ReducedEffects == true, page => page.Find<ComboBox>("SettingsReducedEffects").SelectedIndex == 1);
        yield return new("theme defaults", "appearance", page => page.Click("ResetAppearance"),
            p => p is { UiFamily: null, TerminalFamily: null },
            page => page.Find<ComboBox>("SettingsUiFamily").SelectedIndex == 0 &&
                page.Find<ComboBox>("SettingsTerminalFamily").SelectedIndex == 0);
        yield return new("text size", "appearance", page => page.Click("TerminalFont18"),
            p => p.TerminalFontSize == 18, page => page.Find<Button>("TerminalFont18").BorderThickness.Left == 2 &&
                page.Window.Terminal.TerminalFontSize == 18);
        yield return new("header resources", "terminal", page => page.Select("ResourceHeaderMode", 0),
            p => p.ResourceHeader == ResourceHeaderMode.Off,
            page => page.Find<ComboBox>("ResourceHeaderMode").SelectedIndex == 0);
        foreach (var (name, item) in new[] { ("FooterFolder", FooterItems.Folder), ("FooterGit", FooterItems.Git),
                     ("FooterCpu", FooterItems.Cpu), ("FooterMemory", FooterItems.Memory) })
        {
            // Folder and branch start shown, processor and memory start hidden.
            var hides = item is FooterItems.Folder or FooterItems.Git;
            yield return new(name, "terminal", page => page.Toggle(name), p => p.HiddenFooter.HasFlag(item) == hides,
                page => page.Find<CheckBox>(name).IsChecked == !hides);
        }
        yield return new("footer graphs", "terminal", page => page.Toggle("ShowResourceGraphs"),
            p => p.ShowResourceGraphs, page => page.Find<CheckBox>("ShowResourceGraphs").IsChecked == true);
        yield return new("taskbar flash", "terminal", page => page.Toggle("FlashOnAgentAttention"),
            p => p.FlashOnAgentAttention == false,
            page => page.Find<CheckBox>("FlashOnAgentAttention").IsChecked == false);
        yield return new("copy on select", "terminal", page => page.Toggle("CopyOnSelect"), p => p.CopyOnSelect,
            page => page.Find<CheckBox>("CopyOnSelect").IsChecked == true);
        yield return new("right-click paste", "terminal", page => page.Toggle("RightClickPaste"),
            p => p.RightClickPaste, page => page.Find<CheckBox>("RightClickPaste").IsChecked == true);
        yield return new("terminal limits", "sessions", page => page.Select("DefaultTerminalLimits", 1),
            p => p.DefaultLimits == TerminalJobLimits.Economical,
            page => page.Find<ComboBox>("DefaultTerminalLimits").SelectedIndex == 1);
        yield return new("startup files", "sessions", page => page.Toggle("LoadShellProfile"), p => !p.LoadShellProfile,
            page => page.Find<CheckBox>("LoadShellProfile").IsChecked == false);
        yield return new("custom shell", "sessions", page => page.LeaveWith("CustomShellPath", Environment.ProcessPath!),
            p => p.CustomShell?.ExecutablePath == Environment.ProcessPath,
            page => page.Find<TextBox>("CustomShellPath").Text == Environment.ProcessPath);
        yield return new("Ctrl+wheel zoom", "keyboard", page => page.Toggle("CtrlWheelZoom"), p => !p.CtrlWheelZoom,
            page => page.Find<CheckBox>("CtrlWheelZoom").IsChecked == false);
    }

    private static void CheckFields(DesktopPreferencesStore store)
    {
        using var first = new Page(new TerminalWindow(diagnostic: true));
        using var second = new Page(new TerminalWindow(diagnostic: true));
        using var host = new SubstituteSessionHost();
        var panes = new PaneWorkspaceWindow(null, null);
        host.Serve((SessionController)typeof(PaneWorkspaceWindow).GetField("directory", Members)!
            .GetValue(panes)!);
        try
        {
            panes.Show();
            // The first pane arrives from the host after the window is shown.
            SubstituteSessionHost.WaitUntil(() => Panes(panes).Count > 0, "Settings: the pane window opened no pane.");
            Require(!first.Window.GetVisualDescendants().OfType<Button>()
                    .Any(button => button.Name is "ApplySettings" or "DiscardSettings"), "Settings has no Apply");
            foreach (var field in Fields())
            {
                // A failed save first: the control goes back and a failure notice says why.
                first.Open(field.Page);
                var before = File.ReadAllText(PreferencesFile);
                var notice = first.Window.Notices.History.FirstOrDefault();
                if (field.Name != "theme defaults")
                {
                    using (Lock()) field.Set(first);
                    Require(File.ReadAllText(PreferencesFile) == before && !field.Shows(first),
                        $"{field.Name}: a failed save shows the stored value again");
                    // The same failure again soon is one notice with a newer time.
                    Require(first.Window.Notices.History[0] != notice && first.Window.Notices.History[0] is
                        { Text: CannotSave, Severity: NoticeSeverity.Failure }, $"{field.Name}: a failed save is a failure notice");
                }

                second.Open(field.Page);
                first.Open(field.Page);
                field.Set(first);
                Require(field.Stored(store.Read().Preferences), $"{field.Name}: not saved at once");
                Require(field.Shows(first), $"{field.Name}: the window does not show the saved value");
                Require(field.Shows(second), $"{field.Name}: the second window does not follow");
                var saved = store.Read().Preferences;
                if (Effect(field.Name) is { } effect)
                    Require(effect(second.Window, saved), $"{field.Name}: no effect in the second window");
                if (PaneEffect(field.Name) is { } paneEffect)
                    Require(paneEffect(panes, saved), $"{field.Name}: no effect in the pane window");

                using var reopened = new Page(new TerminalWindow(diagnostic: true));
                reopened.Open(field.Page);
                Require(field.Shows(reopened), $"{field.Name}: lost after reopening");
            }
        }
        finally { panes.Close(); }
        store.Update(_ => DesktopPreferences.Default);
    }

    private static void CheckTextFields(DesktopPreferencesStore store)
    {
        using var page = new Page(new TerminalWindow(diagnostic: true));
        page.Open("sessions");
        page.Select("DefaultTerminalLimits", 2);
        Require(store.Read().Preferences.DefaultLimits == TerminalJobLimits.None, "choosing Custom saves nothing");
        var cpu = page.Find<TextBox>("DefaultTerminalCpuPercent");
        var reason = page.Find<TextBlock>("DefaultTerminalCpuPercentReason");
        // A field without a limit is empty.
        var stored = cpu.Text ?? "";
        foreach (var wrong in new[] { "50", "0", "fast" })
        {
            page.LeaveWith("DefaultTerminalCpuPercent", wrong);
            Require(cpu.Text == wrong && reason.IsEffectivelyVisible &&
                reason.Text == "Enter a number from 0.01 to 40, or leave it empty." &&
                store.Read().Preferences.DefaultLimits == TerminalJobLimits.None, $"CPU limit '{wrong}' is refused");
        }
        Require(((ISolidColorBrush)reason.Foreground!).Color == new ThemeColors(TerminalTheme.Carbon).Danger &&
            ControlAutomationPeer.CreatePeerForElement(cpu).GetHelpText() == reason.Text,
            "a refusal is an alert that the field itself tells");
        cpu.BringIntoView();
        page.Flush();
        VisualConsistencyChecks.Capture(page.Window, TerminalTheme.Carbon, 1, "settings-field-error");
        cpu.Focus();
        page.Press(Key.Escape, PhysicalKey.Escape);
        Require(cpu.Text == stored && !reason.IsVisible && page.SettingsOpen,
            "Escape restores the stored value and stays on the page");
        cpu.Text = "2";
        Require(store.Read().Preferences.DefaultLimits == TerminalJobLimits.None, "typing alone saves nothing");
        page.Press(Key.Enter, PhysicalKey.Enter);
        Require(store.Read().Preferences.DefaultLimits == new TerminalJobLimits(200, null, null), "Enter saves");
        // The button of the page takes the focus before the page goes away.
        cpu.Text = "3";
        page.PointAt("HomeReturnToTerminal");
        Require(store.Read().Preferences.DefaultLimits.CpuBasisPoints == 300 && !page.SettingsOpen,
            "leaving the page saves the field and asks nothing");

        page.Open("sessions");
        var path = page.Find<TextBox>("CustomShellPath");
        var pathReason = page.Find<TextBlock>("CustomShellPathReason");
        var arguments = page.Find<TextBox>("CustomShellArguments");
        var argumentsReason = page.Find<TextBlock>("CustomShellArgumentsReason");
        page.LeaveWith("CustomShellPath", "myshell.cmd");
        Require(path.Text == "myshell.cmd" && pathReason.IsVisible &&
            pathReason.Text == "Choose a local native executable (.exe)." &&
            store.Read().Preferences.CustomShell is null, "a wrapper is refused");
        page.LeaveWith("CustomShellPath", Environment.ProcessPath!);
        Require(!pathReason.IsVisible && store.Read().Preferences.CustomShell is not null, "a program is saved");
        var many = string.Join('\n', Enumerable.Repeat("a", CustomShellSettings.MaximumArguments + 1));
        page.LeaveWith("CustomShellArguments", many);
        Require(argumentsReason.IsVisible && argumentsReason.Text ==
            $"Use at most {CustomShellSettings.MaximumArguments} short arguments without control characters." &&
            arguments.Text == many && store.Read().Preferences.CustomShell!.Arguments.Length == 0,
            "too many arguments are refused");
        var failed = page.Window.Notices.History.FirstOrDefault();
        using (Lock()) page.LeaveWith("CustomShellArguments", "--login");
        Require(string.IsNullOrEmpty(arguments.Text) && !argumentsReason.IsVisible &&
            page.Window.Notices.History[0] != failed && page.Window.Notices.History[0].Text == CannotSave,
            "a failed save restores the arguments");
        page.LeaveWith("CustomShellArguments", "--login");
        Require(store.Read().Preferences.CustomShell!.Arguments is ["--login"], "the arguments are saved");
        // A picked file: the arguments stay with the file that they were saved for.
        var fields = page.Window.GetVisualDescendants().OfType<CustomShellFields>().Single();
        fields.Choose(Environment.ProcessPath!);
        page.Flush();
        Require(store.Read().Preferences.CustomShell!.Arguments is ["--login"], "the same file keeps its arguments");
        var other = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        fields.Choose(other);
        page.Flush();
        Require(store.Read().Preferences.CustomShell is { Arguments.Length: 0 } picked &&
            picked.ExecutablePath.Equals(other, StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(arguments.Text),
            "another file starts without the arguments of the old one");
        page.LeaveWith("CustomShellPath", "");
        Require(store.Read().Preferences.CustomShell is null && string.IsNullOrEmpty(arguments.Text),
            "an empty path removes the custom shell");
        page.LeaveWith("CustomShellArguments", "-i");
        Require(arguments.Text == "-i", "arguments wait for their program");
        store.Update(_ => DesktopPreferences.Default);
    }

    // Nothing changes before the confirmation, and then only the settings of the page.
    private static void CheckReset(DesktopPreferencesStore store)
    {
        store.Update(current => current with { Theme = "Paper", ShowResourceGraphs = true, FlashOnAgentAttention = false });
        using var page = new Page(new TerminalWindow(diagnostic: true));
        page.Open("terminal");
        var changed = store.Read().Preferences;
        var dialog = AlDialogHost.For(page.Window);
        foreach (var answer in new[] { "Cancel", "Reset" })
        {
            page.Click("SettingsReset_terminal");
            SubstituteSessionHost.WaitUntil(() => dialog.Surface is not null, "Reset asks nothing.");
            Require(store.Read().Preferences == changed && dialog.Title == "Reset Terminal?", "nothing changes before the answer");
            var choice = dialog.Surface!.GetVisualDescendants().OfType<Button>()
                .SingleOrDefault(button => WorkspaceButtonStyle.GetCaption(button.Content) == answer)
                ?? throw new InvalidOperationException($"The reset question has no button {answer}.");
            choice.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            page.Flush();
            if (answer == "Cancel") Require(store.Read().Preferences == changed, "Cancel keeps the settings");
        }
        SubstituteSessionHost.WaitUntil(() => !store.Read().Preferences.ShowResourceGraphs, "Reset saved nothing.");
        page.Flush();
        Require(store.Read().Preferences is { FlashOnAgentAttention: null, Theme: "Paper" } &&
            page.Find<CheckBox>("ShowResourceGraphs").IsChecked == false &&
            page.Find<CheckBox>("FlashOnAgentAttention").IsChecked == true, "Reset returns the settings of its page only");
        store.Update(_ => DesktopPreferences.Default);
    }

    // Alt+F4 leaves no field, so the closing window takes what was typed.
    private static void CheckPendingTextOnClose(DesktopPreferencesStore store)
    {
        foreach (var (name, text, stored) in new (string, string, Func<DesktopPreferences, bool>)[]
                 {
                     ("DefaultTerminalCpuPercent", "4", p => p.DefaultLimits.CpuBasisPoints == 400),
                     ("CustomShellPath", Environment.ProcessPath!, p => p.CustomShell is not null),
                     ("DefaultTerminalCpuPercent", "fast", p => p.DefaultLimits.CpuBasisPoints == 400)
                 })
        {
            using var page = new Page(new TerminalWindow(diagnostic: true));
            page.Open("sessions");
            page.Select("DefaultTerminalLimits", 2);
            var box = page.Find<TextBox>(name);
            box.Focus();
            box.Text = text;
            var closed = false;
            page.Window.Closed += (_, _) => closed = true;
            page.Window.Close();
            SubstituteSessionHost.WaitUntil(() => closed, "The window did not close.");
            Require(stored(store.Read().Preferences), $"closing with '{text}' typed in {name}");
        }
        store.Update(_ => DesktopPreferences.Default);
    }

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
        foreach (var (list, shown) in new[] { (shells, "Automatic"), (domains, "Standard (up to 32 terminals)") })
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
            domains.Items.Cast<string>().SequenceEqual(["Standard (up to 32 terminals)", "Small (up to 16 terminals)"]),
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

    private static void CheckOwnTheme(DesktopPreferencesStore store, Action<Window, double> setScaling)
    {
        using var own = new Page(new TerminalWindow(diagnostic: true));
        using var follows = new Page(new TerminalWindow(diagnostic: true));
        own.Open("appearance");
        follows.Open("appearance");
        ChooseOwnTheme(own, "Midnight", capture: true);
        Require(own.Window.Terminal.ColorTheme.Name == "Midnight" && follows.Window.Terminal.ColorTheme.Name == "Carbon" &&
            store.Read().Preferences.Theme == "Carbon", "a theme for this window saves no setting");
        var note = own.Find<TextBlock>("SettingsOwnTheme");
        Require(note.IsEffectivelyVisible && note.Text == "This window uses Midnight. Settings uses Carbon.",
            "the page says which theme the window uses");

        follows.Click("SettingsSwatchPaper");
        Require(own.Window.Terminal.ColorTheme.Name == "Midnight" && follows.Window.Terminal.ColorTheme.Name == "Paper" &&
            note.Text == "This window uses Midnight. Settings uses Paper.", "a window with its own theme keeps it");
        setScaling(own.Window, 1);
        VisualConsistencyChecks.Capture(own.Window, TerminalTheme.All.Single(t => t.Name == "Midnight"), 1,
            "settings-own-theme");

        own.Click("SettingsFollowTheme");
        Require(own.Window.Terminal.ColorTheme.Name == "Paper" && !note.IsEffectivelyVisible,
            "the button returns to the theme from Settings");
        ChooseOwnTheme(own, "Midnight");
        own.Click("SettingsSwatchArctic");
        Require(own.Window.Terminal.ColorTheme.Name == "Arctic" && follows.Window.Terminal.ColorTheme.Name == "Arctic" &&
            !note.IsEffectivelyVisible, "a theme tile drops the window's own theme");
        ChooseOwnTheme(own, "Midnight");
        ChooseOwnTheme(own, null);
        Require(own.Window.Terminal.ColorTheme.Name == "Arctic" && !note.IsEffectivelyVisible,
            "the first row of the list follows Settings");
        store.Update(_ => DesktopPreferences.Default);
    }

    private static void ChooseOwnTheme(Page page, string? theme, bool capture = false)
    {
        var open = (Task)typeof(TerminalWindow).GetMethod("ChooseTheme", Members)!.Invoke(page.Window, null)!;
        page.Flush();
        var choices = page.Find<ListBox>("ThemeChoices");
        Require((string)((TextBlock)((ListBoxItem)choices.Items[0]!).Content!).Text! == "Use the theme from Settings",
            "the first row follows Settings");
        choices.SelectedIndex = theme is null ? 0 : TerminalTheme.All.Select(item => item.Name).ToList().IndexOf(theme) + 1;
        page.Flush();
        if (capture) VisualConsistencyChecks.Capture(page.Window, TerminalTheme.Carbon, 1, "theme-dialog");
        page.Click("ApplyTheme");
        SubstituteSessionHost.Wait(open);
        page.Flush();
    }

    private static void CheckOwnThemeAfterRestart(DesktopPreferencesStore store)
    {
        var folder = Directory.CreateTempSubdirectory("al-window-theme-");
        var snapshots = new WorkspaceSnapshotStore(Path.Combine(folder.FullName, "snapshots.db"));
        var saved = new List<WorkspaceSnapshot>();
        var passed = false;
        try
        {
            using (var own = new Page(new TerminalWindow(diagnostic: true)))
            using (var follows = new Page(new TerminalWindow(diagnostic: true)))
            {
                own.Open("appearance");
                ChooseOwnTheme(own, "Midnight");
                foreach (var page in new[] { own, follows })
                {
                    AddScreen(page.Window);
                    var captured = (WorkspaceWindowSnapshot)typeof(TerminalWindow)
                        .GetMethod("CaptureMainWindow", Members)!.Invoke(page.Window, null)!;
                    var snapshot = new WorkspaceSnapshot(new(Guid.NewGuid(), page.Window.Workspace.Id, DateTimeOffset.UtcNow,
                        "Theme", WorkspaceSnapshotKind.Named, WorkspaceSnapshot.CurrentSchemaVersion), [captured]);
                    snapshots.Save(snapshot);
                    saved.Add(snapshot);
                }
            }
            Require(snapshots.Load(saved[0].Info.Id)!.Windows.Single().ThemeId == "Midnight" &&
                snapshots.Load(saved[1].Info.Id)!.Windows.Single().ThemeId is null,
                "only a window with its own theme records one");

            store.Update(current => current with { Theme = "Paper" });
            using var host = new SubstituteSessionHost();
            foreach (var (snapshot, expected) in saved.Zip(new[] { "Midnight", "Paper" }))
            {
                var window = snapshots.Load(snapshot.Info.Id)!.Windows.Single();
                var plans = WorkspaceRestorePlanner.Plan(snapshots.Load(snapshot.Info.Id)!,
                    new HashSet<string> { "cmd", "pwsh", "powershell", "generic" },
                    TerminalTheme.All.Select(t => t.Name).ToHashSet(), null);
                var restored = new TerminalWindow(true, new WorkspaceContext(snapshot.Info.WorkspaceId));
                host.Serve(restored.Controller);
                SubstituteSessionHost.Wait((Task)typeof(TerminalWindow).GetMethod("ShowRestoredMainWindowAsync", Members)!
                    .Invoke(restored, [window, plans, false, null, false])!);
                try
                {
                    Require(restored.Terminal.ColorTheme.Name == expected, $"restored window uses {expected}");
                }
                finally
                {
                    restored.Close();
                    Dispatcher.UIThread.RunJobs();
                }
            }
            store.Update(_ => DesktopPreferences.Default);
            passed = true;
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (passed) folder.Delete(recursive: true);
            else Console.Error.WriteLine("Window theme files are kept in " + folder.FullName);
        }
    }

    // A screen with one pane that has no terminal, so that the window has something to save.
    private static void AddScreen(TerminalWindow window)
    {
        T Field<T>(string name) => (T)Value(window, name)!;
        var screen = Guid.NewGuid();
        var pane = new WorkspacePane(Guid.NewGuid(), null);
        if (!WorkspaceLayout.TryRestore(pane, pane.PaneId, out var layout)) throw new InvalidOperationException("Layout.");
        var navigation = Field<WindowNavigationState>("navigation");
        var state = Field<WindowPaneState>("paneState");
        navigation.Tabs.AddRestoredView(screen);
        navigation.RestoredScreen = screen;
        state.Layouts.Add(screen, layout);
        state.Views.Add(pane.PaneId, new WorkspacePaneView(pane, _ => { }, TerminalTheme.Carbon));
        navigation.Invalidate();
        typeof(TerminalWindow).GetMethod("Refresh", Members)!.Invoke(window, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static object? Value(TerminalWindow window, string field) =>
        typeof(TerminalWindow).GetField(field, Members)!.GetValue(window);

    private static string PreferencesFile => Path.Combine(DesktopDataFolder.Resolve("Desktop", "AL-preferences-tests",
        "The preferences folder is unavailable.", out _), "preferences.json");

    // Another process that is saving: the next save fails.
    private static FileStream Lock() => new(PreferencesFile + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);

    private static void Require(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException("Settings: " + reason);
    }

    // One window with Settings, driven as a person would.
    internal sealed class Page : IDisposable
    {
        internal TerminalWindow Window { get; }

        internal Page(TerminalWindow window)
        {
            Window = window;
            window.Width = 1100;
            window.Height = 760;
            window.Show();
            WorkspaceToolHostChecks.AllowReturn(window);
            Flush();
        }

        internal bool SettingsOpen => Find<Control>("WorkspaceToolHost").IsVisible;

        internal void Flush() => VisualConsistencyChecks.Flush(Window);

        internal void Open(string page)
        {
            var open = (Task)typeof(TerminalWindow).GetMethod("OpenSettingsAsync", Members)!.Invoke(Window, null)!;
            SubstituteSessionHost.Wait(open);
            Flush();
            Window.GetVisualDescendants().OfType<SettingsView>().Single().NavigateTo(new(page));
            Flush();
        }

        internal T Find<T>(string name) where T : Control =>
            Window.GetVisualDescendants().OfType<T>().SingleOrDefault(control => control.Name == name)
            ?? throw new InvalidOperationException($"No {typeof(T).Name} named {name}.");

        internal void Click(string name)
        {
            Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush();
        }

        internal void Toggle(string name)
        {
            var box = Find<CheckBox>(name);
            box.IsChecked = box.IsChecked != true;
            box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush();
        }

        internal void Select(string name, int index)
        {
            Find<ComboBox>(name).SelectedIndex = index;
            Flush();
        }

        /// <summary>Types a value and moves on to the next field.</summary>
        internal void LeaveWith(string name, string text)
        {
            var box = Find<TextBox>(name);
            box.BringIntoView();
            box.Focus();
            box.Text = text;
            Find<Button>("SettingsPageappearance").Focus();
            Flush();
        }

        /// <summary>Types a value and presses Enter.</summary>
        internal void Type(string name, string text)
        {
            var box = Find<TextBox>(name);
            box.BringIntoView();
            box.Focus();
            box.Text = text;
            Press(Key.Enter, PhysicalKey.Enter);
        }

        internal void Press(Key key, PhysicalKey physical)
        {
            Window.KeyPress(key, RawInputModifiers.None, physical, "");
            Window.KeyRelease(key, RawInputModifiers.None, physical, "");
            Flush();
        }

        internal void PointAt(string name)
        {
            var control = Find<Button>(name);
            var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)!.Value;
            Window.MouseMove(point);
            Window.MouseDown(point, MouseButton.Left);
            Window.MouseUp(point, MouseButton.Left);
            Flush();
        }

        public void Dispose()
        {
            Window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
