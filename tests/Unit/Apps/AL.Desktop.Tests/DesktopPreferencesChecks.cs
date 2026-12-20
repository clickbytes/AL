using AL.Desktop;
using Avalonia.Input;

internal static class DesktopPreferencesChecks
{
    internal static void Run()
    {
        var folder = Directory.CreateTempSubdirectory("al-desktop-preferences-");
        try
        {
            var path = Path.Combine(folder.FullName, "preferences.json");
            var metadata = Directory.CreateDirectory(Path.Combine(folder.FullName, ".git"));
            var nested = Directory.CreateDirectory(Path.Combine(folder.FullName, "nested"));
            File.WriteAllText(Path.Combine(metadata.FullName, "HEAD"), "ref: refs/heads/test/branch\n");
            Require(PaneFooter.Inspect(nested.FullName, true) == "Git · test/branch" &&
                PaneFooter.Inspect(nested.FullName, false) == "" &&
                PaneFooter.CpuText(10_000_000, TimeSpan.FromSeconds(2), 2) == "CPU 25%", "footer Git and CPU");
            var firstWindow = new DesktopPreferencesStore(path);
            Require(firstWindow.Read() == (DesktopPreferences.Default, null), "missing settings use the defaults");
            firstWindow.Update(current => current with { Theme = "Midnight", Shell = "cmd" });
            firstWindow.Update(current => current with { HiddenFooter = FooterItems.Cpu | FooterItems.Git });
            var secondWindow = new DesktopPreferencesStore(path);
            secondWindow.Update(current => current with { Domain = "research", CommandsShortcut = null });
            var restarted = new DesktopPreferencesStore(path);
            var desired = DesktopPreferences.Default with
            {
                Theme = "Midnight", Shell = "cmd", Domain = "research", CommandsShortcut = null,
                HiddenFooter = FooterItems.Cpu | FooterItems.Git
            };
            Require(restarted.Read() == (desired, null), "restart keeps preferences edited by two windows");

            try
            {
                firstWindow.Update(current => current with { CommandsShortcut = Key.P });
                throw new Exception("Conflicting shortcut was saved.");
            }
            catch (InvalidOperationException) { }
            Require(restarted.Read() == (desired, null), "a rejected shortcut leaves the previous copy intact");

            using (new FileStream(path + ".lock", FileMode.Open, FileAccess.Write, FileShare.None))
            {
                try
                {
                    secondWindow.Update(current => current with { Shell = "pwsh" });
                    throw new Exception("A competing writer bypassed the preference lock.");
                }
                catch (IOException) { }
            }
            Require(restarted.Read() == (desired, null), "a failed write leaves the previous copy intact");

            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                try
                {
                    secondWindow.Update(current => current with { Theme = "Paper" });
                    throw new Exception("A replacement while the preferences file was in use succeeded.");
                }
                catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
            }
            Require(restarted.Read() == (desired, null), "a failed replacement keeps the last committed preferences");
            Require(!Directory.EnumerateFiles(folder.FullName, "*.tmp").Any(), "a failed save cleans its temporary copy");

            CheckWindowMerge(Path.Combine(folder.FullName, "two-windows.json"));
            CheckPaneShortcuts(Path.Combine(folder.FullName, "pane-shortcuts.json"));
            CheckTerminalFont(Path.Combine(folder.FullName, "terminal-font.json"));
            CheckFooterMatrix(Path.Combine(folder.FullName, "footers.json"));
            var valid = File.ReadAllText(path);
            foreach (var broken in new[] { "{", "{}", valid.PadLeft(16 * 1024 + 1),
                """{"Version":1,"Theme":"Carbon","CommandsShortcut":null}""",
                """{"Version":1,"Theme":"unknown","CommandsShortcut":null,"PaletteShortcut":null}""",
                valid.Insert(1, "\"Version\":1,"),
                valid.Insert(1, "\"Theme\":\"Carbon\","),
                """{"Version":2,"Theme":"Carbon","CommandsShortcut":null,"PaletteShortcut":null}""" })
            {
                File.WriteAllText(path, broken);
                var before = File.ReadAllBytes(path);
                var (fallback, message) = restarted.Read();
                Require(fallback == DesktopPreferences.Default && message is not null,
                    "damaged or unsupported settings use the defaults with a notice");
                var invoked = false;
                try
                {
                    restarted.Update(current =>
                    {
                        invoked = true;
                        return current with { Theme = "Paper" };
                    });
                    throw new Exception("Invalid preferences were overwritten.");
                }
                catch (InvalidOperationException) { }
                Require(!invoked && File.ReadAllBytes(path).SequenceEqual(before),
                    "invalid documents block the update callback and preserve the original bytes");
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
        Console.WriteLine("Desktop preferences tests passed.");
    }

    private static void CheckFooterMatrix(string path)
    {
        var store = new DesktopPreferencesStore(path);
        var baseline = store.Update(current => current with { Theme = "Midnight", Shell = "cmd" });
        var first = new SettingsPresenter(() => new DesktopPreferencesStore(path));
        var second = new SettingsPresenter(() => new DesktopPreferencesStore(path));
        first.Load();
        second.Load();
        var fields = new[] { FooterItems.Folder, FooterItems.Git, FooterItems.Cpu, FooterItems.Memory };
        for (var mask = 0; mask < 16; mask++)
        foreach (var field in fields)
        foreach (var visible in new[] { false, true })
        {
            var saved = store.Update(_ => baseline with { HiddenFooter = (FooterItems)mask });
            second.AcceptFooter(saved.HiddenFooter);
            var expected = fields.Where(item => item == field ? !visible : saved.HiddenFooter.HasFlag(item))
                .Aggregate((FooterItems)0, (hidden, item) => hidden | item);
            for (var attempt = 0; attempt < 2; attempt++)
            {
                // In the stale view, every unrelated field appears visible.
                first.AcceptFooter(visible ? field : 0);
                var committed = first.ChangeFooter(field, visible)
                    ?? throw new Exception($"Footer change failed: {first.Notice}");
                second.AcceptFooter(committed);
                Require(committed == expected && first.HiddenFooter == expected && second.HiddenFooter == expected &&
                    first.Notice is null && second.Notice is null &&
                    store.Read() == (baseline with { HiddenFooter = expected }, null),
                    $"mask={mask} field={field} visible={visible} attempt={attempt}");
            }
        }
    }

    private static void CheckTerminalFont(string path)
    {
        File.WriteAllText(path, """{"Version":1,"Theme":"Paper","CommandsShortcut":null,"PaletteShortcut":null}""");
        var store = new DesktopPreferencesStore(path);
        var presenter = new SettingsPresenter(() => store);
        Require(presenter.Load().Theme == "Paper" && presenter.TerminalFontSize == 15,
            "legacy v1 settings keep the original terminal size");
        foreach (var size in new[] { 12, 14, 16, 18, 20 })
        {
            store.Update(current => current with { TerminalFontSize = size });
            var other = new SettingsPresenter(() => new DesktopPreferencesStore(path));
            Require(other.Load().Theme == "Paper" && other.TerminalFontSize == size, "terminal size survives restart");
        }
        Require(presenter.Commit(current => current with { TerminalFontSize = 17 }) is null &&
            store.Read().Preferences.TerminalFontSize == 20, "failed font save keeps existing size");
        store.Update(current => current with { TerminalFontSize = null });
        Require(presenter.Load().TerminalFontSize is null && presenter.TerminalFontSize == 15,
            "reset restores default grid metrics");
    }

    private static void CheckPaneShortcuts(string path)
    {
        File.WriteAllText(path, """{"Version":1,"Theme":"Carbon","CommandsShortcut":null,"PaletteShortcut":null}""");
        var store = new DesktopPreferencesStore(path);
        var before = store.Read().Preferences;
        var original = ShortcutSelection.From(before);
        Require(original.Keys.All(key => key is null), "legacy preferences keep disabled bindings");
        var edited = original with { Left = Key.J, Right = Key.L, Zoom = Key.Z, Equalize = Key.E };
        var collision = edited with { Down = Key.J };
        Require(collision.Conflict is { } message && message.Contains("Focus left") && message.Contains("Focus down"),
            "conflict names both actions");
        Require(!(before with { FocusLeft = Key.C }).IsValid(), "reserved key cannot be assigned");
        store.Update(current => current with { Theme = "Paper", HiddenFooter = FooterItems.Cpu });
        store.Update(current => edited.ApplyChanges(original, current));
        var reopened = new DesktopPreferencesStore(path).Read().Preferences;
        Require(ShortcutSelection.From(reopened) == edited, "pane bindings round trip");
        var chord = KeyModifiers.Shift | KeyModifiers.Control;
        Require(WorkspaceShortcuts.TryPaneAction(edited, Key.J, chord, out var index) &&
            ShortcutSelection.Actions[index].Variant == "left", "pane direction resolves by variant");
        Require(!WorkspaceShortcuts.TryPaneAction(edited, Key.C, KeyModifiers.Control, out _) &&
            !WorkspaceShortcuts.TryPaneAction(edited, Key.J, KeyModifiers.Control | KeyModifiers.Alt, out _),
            "Ctrl+C and AltGr remain terminal input");
        var reset = ShortcutSelection.From(DesktopPreferences.Default);
        var restored = store.Update(current => reset.ApplyChanges(edited, current));
        Require(ShortcutSelection.From(restored) == reset && restored.Theme == "Paper" &&
            restored.HiddenFooter == FooterItems.Cpu, "reset only keyboard shortcuts");
    }

    private static void CheckWindowMerge(string path)
    {
        var first = new DesktopPreferencesStore(path);
        var second = new DesktopPreferencesStore(path);
        var defaults = first.Read().Preferences;
        var original = new ShortcutSelection(defaults.CommandsShortcut, defaults.PaletteShortcut);
        first.Update(current => current.WithFooterVisibility(FooterItems.Cpu, visible: false));
        second.Update(current => current.WithFooterVisibility(FooterItems.Git, visible: false));
        Require(first.Read().Preferences.HiddenFooter == (FooterItems.Cpu | FooterItems.Git), "both footer edits survive");
        first.Update(current => current.WithFooterVisibility(FooterItems.Cpu, visible: true));

        // Both editors opened on the same initial selection. Disabling a binding is an explicit edit.
        first.Update(current => (original with { Commands = null }).ApplyChanges(original, current));
        second.Update(current => (original with { Palette = Key.K }).ApplyChanges(original, current));
        var merged = defaults with { HiddenFooter = FooterItems.Git, CommandsShortcut = null, PaletteShortcut = Key.K };
        Require(first.Read() == (merged, null), "shortcuts merge across windows and preserve unrelated settings");

        var collision = original with { Commands = Key.K };
        try
        {
            collision.ApplyChanges(original, first.Read().Preferences);
            throw new Exception("The merged bindings would assign both shortcuts to K.");
        }
        catch (InvalidOperationException) { }
        Require(second.Read() == (merged, null), "a concurrent shortcut conflict leaves both bindings intact");
        var editor = new SettingsPresenter(() => second);
        var stale = editor.ReadShortcuts()!.Value;
        first.Update(current => current with { FocusLeft = Key.J });
        var requested = stale with { Left = Key.L };
        Require(editor.Commit(current => requested.ApplyChanges(stale, current)) is null,
            "same-action concurrent edit is rejected");
        var reopened = editor.ReadShortcuts()!.Value;
        Require(reopened.Left == Key.J && editor.Notice is null &&
            editor.Commit(current => (reopened with { Left = Key.L }).ApplyChanges(reopened, current))?.FocusLeft == Key.L,
            "reopening the editor reloads the committed binding for a retry");
    }

    private static void Require(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
    }
}
