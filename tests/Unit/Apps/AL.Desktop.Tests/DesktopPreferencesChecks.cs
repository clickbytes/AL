using AL.Desktop;
using AL.Session.Contracts;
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
            secondWindow.Update(current => current with { Domain = "research", Shortcuts = NoConsole() });
            var restarted = new DesktopPreferencesStore(path);
            var desired = DesktopPreferences.Default with
            {
                Theme = "Midnight", Shell = "cmd", Domain = "research", Shortcuts = NoConsole(),
                HiddenFooter = FooterItems.Cpu | FooterItems.Git
            };
            Require(Holds(restarted, desired), "restart keeps preferences edited by two windows");

            try
            {
                firstWindow.Update(current => current with { Shortcuts = new() { [WorkspaceActionIds.CommandConsole] = "Ctrl+Shift+P" } });
                throw new Exception("Conflicting shortcut was saved.");
            }
            catch (InvalidOperationException) { }
            Require(Holds(restarted, desired), "a rejected shortcut leaves the previous copy intact");

            using (new FileStream(path + ".lock", FileMode.Open, FileAccess.Write, FileShare.None))
            {
                try
                {
                    secondWindow.Update(current => current with { Shell = "pwsh" });
                    throw new Exception("A competing writer bypassed the preference lock.");
                }
                catch (IOException) { }
            }
            Require(Holds(restarted, desired), "a failed write leaves the previous copy intact");

            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                try
                {
                    secondWindow.Update(current => current with { Theme = "Paper" });
                    throw new Exception("A replacement while the preferences file was in use succeeded.");
                }
                catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
            }
            Require(Holds(restarted, desired), "a failed replacement keeps the last committed preferences");
            Require(!Directory.EnumerateFiles(folder.FullName, "*.tmp").Any(), "a failed save cleans its temporary copy");

            CheckWindowMerge(Path.Combine(folder.FullName, "two-windows.json"));
            CheckPaneShortcuts(Path.Combine(folder.FullName, "pane-shortcuts.json"));
            CheckUnknownShortcut(Path.Combine(folder.FullName, "unknown-shortcut.json"));
            CheckTerminalFont(Path.Combine(folder.FullName, "terminal-font.json"));
            CheckDefaultCpuLimit(Path.Combine(folder.FullName, "terminal-cpu.json"));
            CheckAppearance(Path.Combine(folder.FullName, "appearance.json"));
            CheckSaveAtOnce(Path.Combine(folder.FullName, "at-once.json"));
            CheckFooterMatrix(Path.Combine(folder.FullName, "footers.json"));
            CheckResourceHeader(Path.Combine(folder.FullName, "resource-header.json"));
            CheckFooterDefault(Path.Combine(folder.FullName, "footer-default.json"));
            CheckPageResets();
            CheckPaneWindowActions();
            var valid = File.ReadAllText(path);
            foreach (var broken in new[] { "{", "{}", valid.PadLeft(16 * 1024 + 1),
                """{"Version":1,"Theme":"Carbon","Shortcuts":{"pane.zoom":"Z"}}""",
                """{"Version":1,"Theme":"Carbon","Shortcuts":{"terminal.find":""}}""",
                """{"Version":1,"Theme":"unknown"}""",
                valid.Insert(1, "\"Version\":1,"),
                valid.Insert(1, "\"Theme\":\"Carbon\","),
                """{"Version":2,"Theme":"Carbon"}""" })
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
        File.WriteAllText(path, """{"Version":1,"Theme":"Paper"}""");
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
        ("terminal.copyOnSelect", true, p => p.CopyOnSelect),
        ("terminal.rightClickPaste", true, p => p.RightClickPaste),
        ("terminal.cursorShape", CursorShape.Block, p => p.CursorShape == CursorShape.Block),
        ("terminal.cursorBlink", true, p => p.CursorBlink),
        ("terminal.bell", BellAction.Nothing, p => p.Bell == BellAction.Nothing),
        ("terminal.scrollback", 1_000, p => p.ScrollbackLines == 1_000),
        ("sessions.limits", TerminalJobLimits.Economical, p => p.DefaultLimits == TerminalJobLimits.Economical),
        ("sessions.shell", "cmd", p => p.Shell == "cmd"),
        ("sessions.shellProfile", false, p => !p.LoadShellProfile),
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
        const string partial = """{"Version":1,"Theme":"Carbon"}""";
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
        File.WriteAllText(path, """{"Version":1,"Theme":"Carbon"}""");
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
            LoadShellProfile = false, DefaultLimits = TerminalJobLimits.Economical, Domain = "background",
            CustomShell = custom, CtrlWheelZoom = false, Shortcuts = NoConsole(), CopyOnSelect = true,
            RightClickPaste = true
        };
        DesktopPreferences Reset(string page) => SettingsPageReset.For(page)!.Patch(changed);
        Require(Reset("appearance") == changed with
            {
                Theme = "Carbon", UiFamily = null, TerminalFamily = null, TerminalFontSize = null, ReducedEffects = null
            }, "Appearance resets");
        Require(Reset("terminal") == changed with
            {
                HiddenFooter = FooterItems.Cpu | FooterItems.Memory, ShowResourceGraphs = false,
                ResourceHeader = ResourceHeaderMode.ValuesAndCharts, FlashOnAgentAttention = null,
                CopyOnSelect = false, RightClickPaste = false
            }, "Terminal resets");
        Require(Reset("sessions") == changed with
            {
                Shell = null, LoadShellProfile = true, DefaultLimits = TerminalJobLimits.None, Domain = null
            }, "Sessions & startup resets and keeps the custom shell");
        Require(Reset("keyboard") is { CtrlWheelZoom: true, Shortcuts: null, Theme: "Paper" },
            "Keyboard resets");
        Require(SettingsPageReset.For("agents") is null, "Agent accounts has nothing to reset");
    }

    private static void CheckDefaultCpuLimit(string path)
    {
        File.WriteAllText(path, """{"Version":1,"Theme":"Paper"}""");
        var store = new DesktopPreferencesStore(path);
        var presenter = new SettingsPresenter(() => store);
        Require(presenter.Load().DefaultLimits == TerminalJobLimits.None, "a missing limit means no limit");
        Require(!presenter.Current.ShowResourceGraphs, "a missing graph choice keeps graphs off");
        Require(presenter.Save(new("terminal", "terminal.footer.graphs"), true) &&
            new DesktopPreferencesStore(path).Read().Preferences.ShowResourceGraphs,
            "graph setting persists after reopening preferences");
        var limits = new TerminalJobLimits(125, null, null);
        Require(presenter.Save(new("sessions", "sessions.limits"), limits) &&
            new DesktopPreferencesStore(path).Read().Preferences.DefaultLimits == limits,
            "CPU limit persists at basis point precision");
        Require(!(presenter.Current with { DefaultLimits = limits with { CpuBasisPoints = 0 } }).IsValid() &&
            !(presenter.Current with { DefaultLimits = limits with { CpuBasisPoints = 4001 } }).IsValid(),
            "invalid CPU limits rejected");
    }

    private static void CheckTerminalFont(string path)
    {
        File.WriteAllText(path, """{"Version":1,"Theme":"Paper"}""");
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

    private static void Require(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
    }
}
