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
    }

    private static void Require(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
    }
}
