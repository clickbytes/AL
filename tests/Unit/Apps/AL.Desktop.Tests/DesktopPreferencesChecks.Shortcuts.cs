using AL.Desktop;
using Avalonia.Input;

// Shortcuts: the default table, the keys of a layout, what is refused and how two windows merge.
internal static partial class DesktopPreferencesChecks
{
    private static Dictionary<string, string> NoConsole() => new() { [WorkspaceActionIds.CommandConsole] = "" };

    // A record compares a dictionary by reference, so the shortcuts are compared as a selection.
    private static bool Holds(DesktopPreferencesStore store, DesktopPreferences expected)
    {
        var (saved, message) = store.Read();
        return message is null && saved with { Shortcuts = null } == expected with { Shortcuts = null } &&
            ShortcutSelection.From(saved) == ShortcutSelection.From(expected);
    }

    private static void CheckDefaultShortcuts()
    {
        var plain = ShortcutSelection.From(DesktopPreferences.Default);
        Require(plain.IsValid && plain.Conflict is null, "the default table has no conflict");
        foreach (var (action, chord) in new[]
        {
            ("pane.split.right", "Alt+Shift+Plus"), ("pane.split.down", "Alt+Shift+Minus"),
            ("pane.close", "Ctrl+Shift+W"), ("pane.focus.direction:left", "Alt+Left"),
            ("pane.focus.direction:down", "Alt+Down"), ("pane.resize.direction:right", "Alt+Shift+Right"),
            ("pane.resize.direction:up", "Alt+Shift+Up"), ("pane.zoom", "Ctrl+Shift+Z"), ("pane.equalize", ""),
            ("screen.select:1", "Ctrl+Alt+1"), ("screen.select:9", "Ctrl+Alt+9"), ("screen.new", "Ctrl+Shift+T"),
            ("session.new", "Ctrl+Shift+N"), ("app.settings", "Ctrl+Comma"), ("view.explorer", "Ctrl+Shift+O"),
            ("view.details", "Ctrl+Shift+I"), ("view.fullscreen", "F11"), ("commands.console", "Ctrl+Shift+Space"),
            ("commands.palette", "Ctrl+Shift+P"), ("agent.waiting.next", "Ctrl+Shift+A"),
            ("agents.history", "Ctrl+Shift+Y"), ("terminal.text-size:increase", "Ctrl+Plus"),
            ("terminal.text-size:decrease", "Ctrl+Minus"), ("terminal.text-size:reset", "Ctrl+0"),
            ("terminal.bottom", "")
        })
            Require(plain.Text(action) == chord, $"default of {action} is {chord}");
    }

    private static void CheckPaneShortcuts(string path)
    {
        CheckDefaultShortcuts();
        File.WriteAllText(path, """{"Version":1,"Theme":"Midnight","Shell":"cmd"}""");
        var store = new DesktopPreferencesStore(path);
        var (before, notice) = store.Read();
        Require(notice is null && before is { Theme: "Midnight", Shell: "cmd", Shortcuts: null },
            "a file without shortcuts loads with the default ones");
        var original = ShortcutSelection.From(before);
        var customized = original.With("terminal.text-size:decrease", null)
            .With("terminal.text-size:reset", new KeyChord(Key.K, KeyModifiers.Control));
        Require(customized.ResolveTerminalTextShortcut(Key.Add, KeyModifiers.Control) == TerminalTextSizeAction.Increase &&
            customized.ResolveTerminalTextShortcut(Key.Subtract, KeyModifiers.Control) is null &&
            customized.ResolveTerminalTextShortcut(Key.K, KeyModifiers.Control | KeyModifiers.Shift) is null &&
            customized.ResolveTerminalTextShortcut(Key.K, KeyModifiers.Control) == TerminalTextSizeAction.Reset,
            "customizing one shortcut preserves independent aliases and exact modifiers");

        var edited = original.With("pane.focus.direction:left", new KeyChord(Key.J, KeyModifiers.Control | KeyModifiers.Alt))
            .With("pane.zoom", null)
            .With("pane.equalize", new KeyChord(Key.E, KeyModifiers.Alt))
            .With("terminal.bottom", new KeyChord(Key.F9));
        var collision = edited.With("pane.focus.direction:down", edited["pane.focus.direction:left"]);
        Require(collision.Conflict is { } message && message.Contains("Focus pane left") &&
            message.Contains("Focus pane down"), "conflict names both actions");
        Require(!original.With("pane.zoom", new KeyChord(Key.C, KeyModifiers.Control)).IsValid,
            "a fixed chord cannot be assigned");
        store.Update(current => current with { Theme = "Paper", HiddenFooter = FooterItems.Cpu });
        var written = store.Update(edited.Store);
        Require(written.Shortcuts is { Count: 4 } && written.Shortcuts["pane.zoom"] == "",
            "only changed bindings are stored, a disabled one as empty text");
        var reopened = new DesktopPreferencesStore(path).Read().Preferences;
        Require(ShortcutSelection.From(reopened) == edited, "bindings survive a restart");

        Require(WorkspaceShortcuts.TryPaneAction(edited, Key.J, KeyModifiers.Control | KeyModifiers.Alt,
            out var left) && left.Variant == "left", "pane direction resolves by variant");
        Require(WorkspaceShortcuts.TryPaneAction(original, Key.D2, KeyModifiers.Control | KeyModifiers.Alt,
            out var screen) && screen is { Id: "screen.select", Variant: "2" }, "Ctrl+Alt+2 selects screen 2");
        Require(!WorkspaceShortcuts.TryPaneAction(original, Key.C, KeyModifiers.Control, out _),
            "Ctrl+C remains terminal input");
        CheckAltGr();

        var restored = store.Update(original.Store);
        Require(restored is { Shortcuts: null, Theme: "Paper", HiddenFooter: FooterItems.Cpu },
            "reset only keyboard shortcuts");
    }

    // What AltGr types on two common layouts. Shift changes the letter or adds nothing.
    private static void CheckAltGr()
    {
        const KeyModifiers altGr = KeyModifiers.Control | KeyModifiers.Alt;
        Key[] polish = [Key.A, Key.C, Key.E, Key.L, Key.N, Key.O, Key.S, Key.X, Key.Z];
        // Q, E, 2, 3, 7, 8, 9, 0, sharp s and plus.
        Key[] german = [Key.Q, Key.E, Key.D2, Key.D3, Key.D7, Key.D8, Key.D9, Key.D0, Key.OemOpenBrackets,
            Key.OemPlus];
        foreach (var (layout, typed) in new[] { ("Polish", polish), ("German", german) })
        {
            bool Types(Key key, bool shifted) => typed.Contains(key);
            foreach (var key in typed)
            {
                Require(WorkspaceShortcuts.TypesText(key, altGr, Types) &&
                    WorkspaceShortcuts.TypesText(key, altGr | KeyModifiers.Shift, Types),
                    $"{layout}: AltGr with {key} stays terminal input");
                Require(!WorkspaceShortcuts.TypesText(key, KeyModifiers.Control, Types) &&
                    !WorkspaceShortcuts.TypesText(key, KeyModifiers.Alt, Types) &&
                    !WorkspaceShortcuts.TypesText(key, KeyModifiers.Control | KeyModifiers.Shift, Types),
                    $"{layout}: {key} without AltGr can be a shortcut");
            }
            Require(!WorkspaceShortcuts.TypesText(Key.J, altGr, Types), $"{layout}: AltGr with J can be a shortcut");

            var recorder = new ShortcutRecorder(ShortcutCatalog.Actions[ShortcutCatalog.IndexOf("pane.zoom")],
                ShortcutSelection.Default, Types);
            var chord = new KeyChord(typed[0], altGr);
            recorder.Press(chord);
            Require(recorder.Confirm() is null && !recorder.Conflicts &&
                recorder.Refusal == $"{chord} types a character on this keyboard layout.",
                $"{layout}: a chord that types is not recorded");
            recorder.Press(new KeyChord(Key.J, altGr));
            Require(recorder.Confirm() is not null, $"{layout}: a chord that types nothing is recorded");
        }
        var shiftOnly = false;
        WorkspaceShortcuts.TypesText(Key.E, altGr | KeyModifiers.Shift, (_, shifted) => shiftOnly = shifted);
        Require(shiftOnly, "the layout is asked with Shift");
    }

    // A new action of the catalog must be given to the pane window, its terminals or the list of those it has not.
    private static void CheckPaneWindowActions()
    {
        var answers = new[]
        {
            PaneWorkspaceWindow.CarriedActions, PaneWorkspaceWindow.TerminalActions, PaneWorkspaceWindow.AbsentActions
        };
        foreach (var action in ShortcutCatalog.Actions)
        {
            Require(answers.Count(ids => ids.Contains(action.Id)) == 1,
                $"the pane window answers {action.Key} in one way");
            Require(action.Place != "Terminal" || action.Id == "terminal.find" ||
                !PaneWorkspaceWindow.AbsentActions.Contains(action.Id), $"a pane window terminal has {action.Key}");
        }
    }

    // An action can be gone from the catalog. Its binding costs no other setting.
    private static void CheckUnknownShortcut(string path)
    {
        File.WriteAllText(path,
            """{"Version":1,"Theme":"Midnight","Shortcuts":{"pane.detach":"Ctrl+Alt+D","pane.zoom":""}}""");
        var store = new DesktopPreferencesStore(path);
        var (read, notice) = store.Read();
        Require(notice is null && read.Theme == "Midnight" && ShortcutSelection.From(read)["pane.zoom"] is null,
            "a binding of an unknown action leaves every other setting");
        var saved = store.Update(current => current with { Theme = "Paper" });
        Require(saved.Shortcuts?.ContainsKey("pane.detach") == true, "another setting saves beside the unknown binding");
        var changed = store.Update(ShortcutSelection.From(saved).With("pane.equalize", new KeyChord(Key.F8)).Store);
        Require(changed.Shortcuts is { Count: 2 } && !changed.Shortcuts.ContainsKey("pane.detach"),
            "a change of the shortcuts drops the unknown binding");
    }

    private static void CheckWindowMerge(string path)
    {
        const string console = "commands.console", palette = "commands.palette", zoom = "pane.zoom";
        var chordK = new KeyChord(Key.K, KeyModifiers.Control | KeyModifiers.Shift);
        var first = new DesktopPreferencesStore(path);
        var second = new DesktopPreferencesStore(path);
        var defaults = first.Read().Preferences;
        first.Update(current => current.WithFooterVisibility(FooterItems.Cpu, visible: false));
        second.Update(current => current.WithFooterVisibility(FooterItems.Git, visible: false));
        Require(first.Read().Preferences.HiddenFooter == (FooterItems.Git | FooterItems.Cpu | FooterItems.Memory), "both footer edits survive");
        first.Update(current => current.WithFooterVisibility(FooterItems.Cpu, visible: true));

        // Each change is one action, applied to what is stored by then.
        first.Update(new ShortcutEdit(console, null).Apply);
        second.Update(new ShortcutEdit(palette, chordK).Apply);
        var merged = defaults with
        {
            HiddenFooter = FooterItems.Git | FooterItems.Memory,
            Shortcuts = new() { [console] = "", [palette] = chordK.ToString() }
        };
        Require(Holds(first, merged), "shortcuts merge across windows and preserve unrelated settings");

        var editor = new SettingsPresenter(() => second);
        Require(editor.Commit(new ShortcutEdit(console, chordK).Apply) is null && editor.Notice is not null &&
            Holds(first, merged), "a change that conflicts with what is stored leaves both bindings intact");
        var moved = editor.Commit(new ShortcutEdit(console, chordK, palette).Apply);
        Require(moved is not null && ShortcutSelection.From(moved) is var keys && keys[console] == chordK &&
            keys[palette] is null, "moving the keys clears the other action");

        var recorder = new ShortcutRecorder(ShortcutCatalog.Actions[ShortcutCatalog.IndexOf(zoom)],
            ShortcutSelection.Default);
        recorder.Press(new KeyChord(Key.J));
        Require(recorder.Confirm() is null && !recorder.Conflicts &&
            recorder.Refusal == "J cannot be used. Use Ctrl or Alt with a key, or a function key.", "a refused key");
        foreach (var reserved in new[] { "Alt+F4", "Alt+Space" })
        {
            var chord = KeyChord.Parse(reserved)!.Value;
            Require(chord is { IsReserved: true, IsAssignable: false }, reserved + " cannot be assigned");
            recorder.Press(chord);
            Require(recorder.Confirm() is null && !recorder.Conflicts &&
                recorder.Refusal == reserved + " cannot be used. Windows keeps it.", reserved + " is refused");
        }
        Require(new KeyChord(Key.F4, KeyModifiers.Control).IsAssignable &&
            new KeyChord(Key.Space, KeyModifiers.Control | KeyModifiers.Alt).IsAssignable, "only Alt alone is kept");
        recorder.Press(new KeyChord(Key.P, KeyModifiers.Control | KeyModifiers.Shift));
        Require(recorder.Confirm() is null && recorder.CanMove && recorder.Move()?.TakenFrom == palette &&
            recorder.Refusal == "Ctrl+Shift+P is used by “Command palette”.", "a conflict names the other action");
        recorder.Press(new KeyChord(Key.C, KeyModifiers.Control));
        Require(recorder.Conflicts && !recorder.CanMove && recorder.Move() is null, "fixed keys cannot be moved");
    }
}
