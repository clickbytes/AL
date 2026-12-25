using AL.Desktop;
using Avalonia.Input;
using System.Text.Json;

internal static class DesktopPreferencesChecks
{
    internal static void Run()
    {
        var folder = Directory.CreateTempSubdirectory("al-desktop-preferences-");
        var oldInstance = Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE");
        var passed = false;
        try
        {
            CheckFileHelpers(folder.FullName);
            CheckDataFolderResolution();
            var path = Path.Combine(folder.FullName, "preferences.json");
            var metadata = Directory.CreateDirectory(Path.Combine(folder.FullName, ".git"));
            var nested = Directory.CreateDirectory(Path.Combine(folder.FullName, "nested"));
            File.WriteAllText(Path.Combine(metadata.FullName, "HEAD"), "ref: refs/heads/test/branch\n");
            Require(PaneFooter.Inspect(nested.FullName, true) == "Git · test/branch" &&
                PaneFooter.Inspect(nested.FullName, false) == "", "footer Git");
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
            CheckDefaultCpuLimit(Path.Combine(folder.FullName, "terminal-cpu.json"));
            CheckAppearance(Path.Combine(folder.FullName, "appearance.json"));
            CheckSaveAtOnce(Path.Combine(folder.FullName, "at-once.json"));
            CheckFooterMatrix(Path.Combine(folder.FullName, "footers.json"));
            CheckResourceHeader(Path.Combine(folder.FullName, "resource-header.json"));
            CheckFooterDefault(Path.Combine(folder.FullName, "footer-default.json"));
            CheckPageResets();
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
            passed = true;
        }
        finally
        {
            Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", oldInstance);
            if (passed) folder.Delete(recursive: true);
            else Console.Error.WriteLine($"Desktop preferences check failed; temporary files retained at {folder.FullName}");
        }
        Console.WriteLine("Desktop preferences tests passed.");
    }

    private static void CheckFileHelpers(string folder)
    {
        var path = Path.Combine(folder, "atomic-check.bin");
        AtomicFile.Write(path, stream => stream.Write(new byte[] { 1, 2, 3 }));
        Require(File.ReadAllBytes(path).SequenceEqual(new byte[] { 1, 2, 3 }), "atomic file writes complete contents");
        try { AtomicFile.Write(path, _ => throw new IOException("injected write failure")); }
        catch (IOException) { }
        Require(File.ReadAllBytes(path).SequenceEqual(new byte[] { 1, 2, 3 }) &&
            !Directory.EnumerateFiles(folder, "atomic-check.bin.*.tmp").Any(),
            "failed atomic writes preserve destination and clean temporary file");

        var jsonPath = Path.Combine(folder, "versioned.json");
        var type = DesktopPreferencesJson.Default.DesktopPreferences;
        (JsonFileState State, DesktopPreferences? Value) Read() =>
            VersionedJsonFile.Read(jsonPath, type, DesktopPreferences.Default.Version, 16 * 1024, value => value.IsValid());
        Require(Read().State == JsonFileState.Missing, "missing versioned files are reported as missing");
        File.WriteAllText(jsonPath, new string(' ', 16 * 1024 + 1));
        Require(Read().State == JsonFileState.Invalid, "oversized versioned files are invalid");
        foreach (var invalid in new[] { "{}", "{\"Version\":\"1\"}", "{\"Version\":1,\"Version\":1}" })
        {
            File.WriteAllText(jsonPath, invalid);
            Require(Read().State == JsonFileState.Invalid, "missing, non-numeric or duplicate versions are invalid");
        }
        File.WriteAllText(jsonPath, "{\"Version\":2}");
        Require(Read().State == JsonFileState.Unsupported, "unsupported versions are distinguished");
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(DesktopPreferences.Default with { Theme = "unknown" }, type));
        Require(Read().State == JsonFileState.Invalid, "invalid model values are rejected");
        VersionedJsonFile.Write(jsonPath, DesktopPreferences.Default, type);
        Require(Read() is { State: JsonFileState.Valid, Value: not null }, "valid source-generated JSON round-trips");
    }

    private static void CheckDataFolderResolution()
    {
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", null);
        var normal = DesktopDataFolder.Resolve("AL-test", "AL-workspace-tests", "unavailable", out var normalIsolated);
        Require(!normalIsolated, "normal data folders are not isolated");
        Require(normal == Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AL", "AL-test"),
            "normal data folder resolves under local application data");
        var instance = Guid.NewGuid();
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", instance.ToString());
        var isolated = DesktopDataFolder.Resolve("AL-test", "AL-workspace-tests", "unavailable", out var isIsolated);
        Require(isIsolated, "session data folders are isolated");
        Require(isolated == Path.Combine(Path.GetTempPath(), "AL-workspace-tests", instance.ToString("N")),
            "session data folder resolves to its isolated temp path");
    }

    private static void CheckAppearance(string path)
    {
        File.WriteAllText(path, """{"Version":1,"Theme":"Paper","CommandsShortcut":null,"PaletteShortcut":null}""");
        var store = new DesktopPreferencesStore(path);
        var partial = store.Read().Preferences;
        Require(partial.UiFamily is null && partial.TerminalFamily is null && partial.ReducedEffects is null,
            "missing appearance choices are inherited");

        var saved = store.Update(current => current with
        {
            UiFamily = "Missing UI Family", TerminalFamily = "Missing Mono Family", ReducedEffects = false
        });
        var installedUi = new HashSet<string>(["Segoe UI", "Arial"], StringComparer.OrdinalIgnoreCase);
        var installedMono = new HashSet<string>(["Consolas", "Cascadia Mono"], StringComparer.OrdinalIgnoreCase);
        var paper = AppearanceResolver.Resolve(TerminalTheme.All.Single(theme => theme.Name == "Paper"), saved, installedUi, installedMono);
        Require(paper.UiFamily == "Segoe UI" && paper.TerminalFamily == "Consolas" &&
            paper.UiFamilyOverride == "Missing UI Family" && paper.TerminalFamilyOverride == "Missing Mono Family" &&
            paper.ReducedEffectsOverride == false && !paper.ReducedEffects,
            "missing installed fonts resolve locally while stored overrides remain intact");
        var reopened = new DesktopPreferencesStore(path).Read().Preferences;
        Require(reopened == saved, "appearance choices round trip without dropping missing families");
        var editor = new SettingsPresenter(() => new DesktopPreferencesStore(path));
        editor.Load();
        var draft = reopened with { UiFamily = "Arial", TerminalFamily = "Cascadia Mono", ReducedEffects = true };
        Require(editor.Commit(_ => draft) == draft && editor.Current == draft,
            "accepted appearance draft replaces committed presenter state");
        editor.AcceptAppearance(saved);
        Require(editor.Current == saved, "other windows can accept the committed appearance");

        var markerPicker = new WorkspaceMarkerPicker("package");
        Require(markerPicker.SelectedMarkerId == "package", "marker picker opens on the saved marker");
        markerPicker.SelectedIndex = 0;
        Require(markerPicker.SelectedMarkerId is null, "marker picker clear choice removes the marker");
        var unknownMarker = new WorkspaceMarkerPicker("future-marker");
        Require(unknownMarker.SelectedMarkerId == "future-marker", "unknown saved marker remains selected until explicitly cleared");

        var contrast = AppearanceResolver.Resolve(TerminalTheme.All.Single(theme => theme.Name == "Contrast"), reopened, installedUi, installedMono);
        Require(contrast.Roles == TerminalTheme.All.Single(theme => theme.Name == "Contrast").Roles &&
            contrast.UiFamily == "Segoe UI" && contrast.TerminalFamily == "Consolas" && contrast.ReducedEffects &&
            TerminalTheme.All.Count == 8 && TerminalTheme.All.All(theme => !string.IsNullOrWhiteSpace(theme.Roles.TabCpuCritical)),
            "theme switching preserves appearance overrides and every theme supplies roles");
        var inherited = AppearanceResolver.Resolve(TerminalTheme.All.Single(theme => theme.Name == "Contrast"),
            DesktopPreferences.Default, installedUi, installedMono);
        Require(inherited.ReducedEffects, "Contrast enables reduced effects by default");
    }

    // Every field of Settings: what it saves, and what it then stores.
    private static readonly (string Field, object? Value, Func<DesktopPreferences, bool> Stored)[] savedFields =
    [
        ("appearance.theme", TerminalTheme.All.Single(theme => theme.Name == "Paper"), p => p.Theme == "Paper"),
        ("appearance.uiFont", "Segoe UI", p => p.UiFamily == "Segoe UI"),
        ("appearance.terminalFont", "Consolas", p => p.TerminalFamily == "Consolas"),
        ("appearance.effects", true, p => p.ReducedEffects == true),
        ("terminal.textSize", 18, p => p.TerminalFontSize == 18),
        ("terminal.footer.folder", false, p => p.HiddenFooter.HasFlag(FooterItems.Folder)),
        ("terminal.footer.gitBranch", false, p => p.HiddenFooter.HasFlag(FooterItems.Git)),
        ("terminal.footer.cpu", true, p => !p.HiddenFooter.HasFlag(FooterItems.Cpu)),
        ("terminal.footer.memory", true, p => !p.HiddenFooter.HasFlag(FooterItems.Memory)),
        ("terminal.footer.graphs", true, p => p.ShowResourceGraphs),
        ("terminal.header.resources", ResourceHeaderMode.Off, p => p.ResourceHeader == ResourceHeaderMode.Off),
        ("terminal.agentAttention", false, p => p.FlashOnAgentAttention == false),
        ("sessions.cpuLimit", 125, p => p.DefaultTerminalCpuBasisPoints == 125),
        ("sessions.shell", "cmd", p => p.Shell == "cmd"),
        ("sessions.shellProfile", true, p => p.LoadShellProfile),
        ("sessions.customShell", new CustomShellSettings(Environment.ProcessPath!, ["--login"]),
            p => p.CustomShell is { Arguments: ["--login"] } custom && custom.ExecutablePath == Environment.ProcessPath),
        ("sessions.domain", "background", p => p.Domain == "background"),
        ("keyboard.ctrlWheelZoom", false, p => !p.CtrlWheelZoom)
    ];

    private static void CheckSaveAtOnce(string path)
    {
        var store = new DesktopPreferencesStore(path);
        store.Update(current => current);
        var presenter = new SettingsPresenter(() => new DesktopPreferencesStore(path));
        presenter.Load();

        foreach (var (field, value, stored) in savedFields)
        {
            var target = new SettingsTarget("", field);
            var before = File.ReadAllText(path);
            Require(!stored(store.Read().Preferences), $"{field} starts with another value");

            using (new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
                Require(!presenter.Save(target, value) && presenter.Notice ==
                    "Desktop preferences could not be saved. Existing settings are unchanged." &&
                    File.ReadAllText(path) == before && !stored(presenter.Current),
                    $"a failed save of {field} keeps the stored value and says so");

            Require(presenter.Save(target, value) && presenter.Notice is null && stored(presenter.Current), $"{field} is saved");
            var reopened = new SettingsPresenter(() => new DesktopPreferencesStore(path));
            Require(stored(reopened.Load()), $"{field} survives reopening the preferences");
        }

        // A save changes its own field only, also after another window has saved something else.
        store.Update(current => current with { Shell = "pwsh" });
        Require(presenter.Save(new("", "appearance.uiFont"), "Consolas") &&
            store.Read().Preferences is { Shell: "pwsh", UiFamily: "Consolas", TerminalFamily: "Consolas" },
            "a save keeps what another window saved");
        Require(presenter.Save(new("", "appearance.themeFonts"), null) &&
            store.Read().Preferences is { UiFamily: null, TerminalFamily: null, ReducedEffects: true, Theme: "Paper" },
            "the theme fonts are one save and keep the theme");
        Require(presenter.Save(new("", "sessions.customShell"), null) && store.Read().Preferences.CustomShell is null,
            "the custom shell is removed");
        try
        {
            presenter.Save(new("", "appearance.theme"), "unknown");
            throw new Exception("An unknown theme was saved.");
        }
        catch (ArgumentException) { }

        using (new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
            Require(!presenter.Save(new("", "sessions.shellProfile"), false) && presenter.Notice is not null, "a failure");
        presenter.AcceptAppearance(store.Read().Preferences);
        Require(presenter.Notice is null, "a save of another window ends the notice of a failure");

        Require(CpuLimitText.TryRead("0.01", out var smallest) && smallest == 1 &&
            CpuLimitText.TryRead(" 40 ", out var largest) && largest == 4000 &&
            CpuLimitText.TryRead("1,25", out var comma) && comma == 125 &&
            new[] { "", "0", "0.001", "40.01", "-1", "5%", "1.2.3", "five" }.All(text => !CpuLimitText.TryRead(text, out _)),
            "the CPU limit takes a number from 0.01 to 40");
    }

    private static void CheckResourceHeader(string path)
    {
        const string partial = """{"Version":1,"Theme":"Carbon","CommandsShortcut":null,"PaletteShortcut":null}""";
        File.WriteAllText(path, partial);
        var store = new DesktopPreferencesStore(path);
        var (preferences, notice) = store.Read();
        Require(notice is null && preferences.ResourceHeader == ResourceHeaderMode.ValuesAndCharts,
            "a missing header mode is the default");

        foreach (var mode in Enum.GetValues<ResourceHeaderMode>())
        {
            store.Update(current => current with { ResourceHeader = mode });
            var (saved, readNotice) = new DesktopPreferencesStore(path).Read();
            Require(readNotice is null && saved.ResourceHeader == mode, "resource header mode survives restart");
        }

        File.WriteAllText(path, partial.Insert(1, "\"ResourceHeader\":99,"));
        var (fallback, invalidNotice) = store.Read();
        Require(fallback == DesktopPreferences.Default && invalidNotice is not null,
            "unknown resource header mode reports an invalid document");
    }

    private static void CheckFooterMatrix(string path)
    {
        var store = new DesktopPreferencesStore(path);
        var baseline = store.Update(current => current with { Theme = "Midnight", Shell = "cmd" });
        var fields = new[] { FooterItems.Folder, FooterItems.Git, FooterItems.Cpu, FooterItems.Memory };
        for (var mask = 0; mask < 16; mask++)
        foreach (var field in fields)
        foreach (var visible in new[] { false, true })
        {
            var saved = store.Update(_ => baseline with { HiddenFooter = (FooterItems)mask });
            var expected = fields.Where(item => item == field ? !visible : saved.HiddenFooter.HasFlag(item))
                .Aggregate((FooterItems)0, (hidden, item) => hidden | item);
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var committed = new DesktopPreferencesStore(path)
                    .Update(current => current.WithFooterVisibility(field, visible)).HiddenFooter;
                Require(committed == expected && store.Read() == (baseline with { HiddenFooter = expected }, null),
                    $"mask={mask} field={field} visible={visible} attempt={attempt}");
            }
        }
    }

    private static void CheckFooterDefault(string path)
    {
        File.WriteAllText(path, """{"Version":1,"Theme":"Carbon","CommandsShortcut":null,"PaletteShortcut":null}""");
        var store = new DesktopPreferencesStore(path);
        Require(store.Read().Preferences.HiddenFooter == (FooterItems.Cpu | FooterItems.Memory),
            "a file without the footer field hides processor and memory");
        store.Update(current => current with { HiddenFooter = default });
        Require(store.Read().Preferences.HiddenFooter == default, "a footer with everything shown is kept");
    }

    // Each page returns its own settings and nothing else.
    private static void CheckPageResets()
    {
        var custom = new CustomShellSettings(Environment.ProcessPath!, []);
        var changed = DesktopPreferences.Default with
        {
            Theme = "Paper", UiFamily = "Segoe UI", TerminalFamily = "Consolas", TerminalFontSize = 18,
            ReducedEffects = true, HiddenFooter = default, ShowResourceGraphs = true,
            ResourceHeader = ResourceHeaderMode.Off, FlashOnAgentAttention = false, Shell = "cmd",
            LoadShellProfile = true, DefaultTerminalCpuBasisPoints = 1000, Domain = "background",
            CustomShell = custom, CtrlWheelZoom = false, CommandsShortcut = null
        };
        DesktopPreferences Reset(string page) => SettingsPageReset.For(page)!.Patch(changed);
        Require(Reset("appearance") == changed with
            {
                Theme = "Carbon", UiFamily = null, TerminalFamily = null, TerminalFontSize = null, ReducedEffects = null
            }, "Appearance resets");
        Require(Reset("terminal") == changed with
            {
                HiddenFooter = FooterItems.Cpu | FooterItems.Memory, ShowResourceGraphs = false,
                ResourceHeader = ResourceHeaderMode.ValuesAndCharts, FlashOnAgentAttention = null
            }, "Terminal resets");
        Require(Reset("sessions") == changed with
            {
                Shell = null, LoadShellProfile = false, DefaultTerminalCpuBasisPoints = 500, Domain = null
            }, "Sessions & startup resets and keeps the custom shell");
        Require(Reset("keyboard") is { CtrlWheelZoom: true, CommandsShortcut: Key.Space, Theme: "Paper" },
            "Keyboard resets");
        Require(SettingsPageReset.For("agents") is null, "Agent accounts has nothing to reset");
    }

    private static void CheckDefaultCpuLimit(string path)
    {
        File.WriteAllText(path, """{"Version":1,"Theme":"Paper","CommandsShortcut":null,"PaletteShortcut":null}""");
        var store = new DesktopPreferencesStore(path);
        var presenter = new SettingsPresenter(() => store);
        Require(presenter.Load().DefaultTerminalCpuBasisPoints == 500, "a missing CPU limit is the default");
        Require(!presenter.Current.ShowResourceGraphs, "a missing graph choice keeps graphs off");
        Require(presenter.Save(new("terminal", "terminal.footer.graphs"), true) &&
            new DesktopPreferencesStore(path).Read().Preferences.ShowResourceGraphs,
            "graph setting persists after reopening preferences");
        Require(presenter.Save(new("sessions", "sessions.cpuLimit"), 125) &&
            new DesktopPreferencesStore(path).Read().Preferences.DefaultTerminalCpuBasisPoints == 125,
            "CPU limit persists at basis point precision");
        Require(!(presenter.Current with { DefaultTerminalCpuBasisPoints = 0 }).IsValid() &&
            !(presenter.Current with { DefaultTerminalCpuBasisPoints = 4001 }).IsValid(), "invalid CPU limits rejected");
    }

    private static void CheckTerminalFont(string path)
    {
        File.WriteAllText(path, """{"Version":1,"Theme":"Paper","CommandsShortcut":null,"PaletteShortcut":null}""");
        var store = new DesktopPreferencesStore(path);
        var presenter = new SettingsPresenter(() => store);
        Require(presenter.Load().Theme == "Paper" && presenter.TerminalFontSize == 15,
            "a missing terminal size keeps the built-in size");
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
        Require(original.Keys.Take(8).All(key => key is null), "disabled bindings stay disabled");
        Require(before.CtrlWheelZoom && original.ZoomIn == Key.OemPlus && original.ZoomOut == Key.OemMinus &&
            original.ZoomReset == Key.D0, "missing text shortcut fields inherit their defaults");
        var customized = original with { ZoomOut = null, ZoomReset = Key.K };
        Require(customized.ResolveTerminalTextShortcut(Key.Add, KeyModifiers.Control) == TerminalTextSizeAction.Increase &&
            customized.ResolveTerminalTextShortcut(Key.Subtract, KeyModifiers.Control) is null &&
            customized.ResolveTerminalTextShortcut(Key.K, KeyModifiers.Control | KeyModifiers.Shift) is null &&
            customized.ResolveTerminalTextShortcut(Key.K, KeyModifiers.Control) == TerminalTextSizeAction.Reset,
            "customizing one shortcut preserves independent aliases and exact modifiers");
        var edited = original with { Left = Key.J, Right = Key.L, Zoom = Key.Z, Equalize = Key.E,
            SplitRight = Key.B, SplitDown = Key.D, NewSession = Key.G, ScrollBottom = Key.M };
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
        foreach (var (key, action) in new[] { (Key.B, "pane.split.right"), (Key.D, "pane.split.down"),
            (Key.G, "session.new"), (Key.M, "terminal.bottom") })
            Require(WorkspaceShortcuts.TryPaneAction(edited, key, chord, out var slot) && ShortcutSelection.Actions[slot].Id == action,
                "optional binding routes to " + action);
        Require(!WorkspaceShortcuts.TryPaneAction(edited, Key.C, KeyModifiers.Control, out _) &&
            !WorkspaceShortcuts.TryPaneAction(edited, Key.J, KeyModifiers.Control | KeyModifiers.Alt, out _),
            "Ctrl+C and AltGr remain terminal input");
        var reset = ShortcutSelection.From(DesktopPreferences.Default);
        var restored = store.Update(current => reset.ApplyChanges(edited, current));
        Require(ShortcutSelection.From(restored) == reset && restored.Theme == "Paper" &&
            restored.HiddenFooter == FooterItems.Cpu, "reset only keyboard shortcuts");
        store.Update(current => current with { CtrlWheelZoom = false, ZoomInShortcut = null });
        var disabled = new DesktopPreferencesStore(path).Read().Preferences;
        Require(!disabled.CtrlWheelZoom && disabled.ZoomInShortcut is null, "explicitly disabled shortcuts survive restart");
    }

    private static void CheckWindowMerge(string path)
    {
        var first = new DesktopPreferencesStore(path);
        var second = new DesktopPreferencesStore(path);
        var defaults = first.Read().Preferences;
        var original = new ShortcutSelection(defaults.CommandsShortcut, defaults.PaletteShortcut);
        first.Update(current => current.WithFooterVisibility(FooterItems.Cpu, visible: false));
        second.Update(current => current.WithFooterVisibility(FooterItems.Git, visible: false));
        Require(first.Read().Preferences.HiddenFooter == (FooterItems.Git | FooterItems.Cpu | FooterItems.Memory), "both footer edits survive");
        first.Update(current => current.WithFooterVisibility(FooterItems.Cpu, visible: true));

        // Both editors opened on the same initial selection. Disabling a binding is an explicit edit.
        first.Update(current => (original with { Commands = null }).ApplyChanges(original, current));
        second.Update(current => (original with { Palette = Key.K }).ApplyChanges(original, current));
        var merged = defaults with { HiddenFooter = FooterItems.Git | FooterItems.Memory, CommandsShortcut = null, PaletteShortcut = Key.K };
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
