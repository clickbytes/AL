using AL.Agents;
using AL.Desktop;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.VisualTree;
using static SubstituteSessionHost;

/// <summary>A preference broadcast must remove tools that are already in use, including previously listed commands.</summary>
internal static class OptionalFeaturesViewChecks
{
    internal static void Run()
    {
        const string variable = "AL_SESSION_INSTANCE";
        var previous = Environment.GetEnvironmentVariable(variable);
        var instance = Guid.NewGuid();
        Environment.SetEnvironmentVariable(variable, instance.ToString("D"));
        string[] roots = [];
        try
        {
            roots = [AssistantOptions.Root, Path.GetDirectoryName(WorkspaceStorage.LastWorkspacePath())!,
                Path.GetDirectoryName(AgentProfileLocation.Resolve())!,
                DesktopDataFolder.Resolve("Desktop", "AL-preferences-tests", "No test preference storage.", out _),
                DesktopDataFolder.Resolve("Recipes", "AL-recipe-tests", "No test recipe storage.", out _)];
            Require(roots.All(path => Path.GetFileName(path) == instance.ToString("N")), "Test folders are not isolated.");
            var services = new AppServices();
            try { Exercise(services); }
            finally
            {
                Wait(services.Assistant.EndAsync());
                services.Voice.Dispose();
            }
        }
        catch
        {
            Console.Error.WriteLine($"Optional tool fixtures retained at {string.Join(", ", roots)}");
            throw;
        }
        finally { Environment.SetEnvironmentVariable(variable, previous); }
        foreach (var root in roots)
            if (Path.GetFileName(root) == instance.ToString("N") && Directory.Exists(root))
                Directory.Delete(root, true);
        Console.WriteLine("PASS switching optional tools in two windows retires old commands and preserves selection and consent");
    }

    private static void Exercise(AppServices services)
    {
        var project = services.Stores.Projects().Create("Example").Id;
        new AssistantOptions([new(project, "Example", null, null)], null, 90, false).Save();
        var speech = new AssistantVoiceOptions { ListenOnOpen = true, Sounds = false, Warm = false, HoldMs = 800 };
        speech.Save();
        var voice = new VoiceChecks.Speech { Refuse = true };
        var requested = 0;
        using var host = new SubstituteSessionHost();
        var window = new TerminalWindow(diagnostic: true, workspace: WorkspaceContext.Create(), services: services)
        {
            Width = 1080, Height = 670,
            CreateVoiceSource = () => { requested++; return voice; }
        };
        var other = new TerminalWindow(diagnostic: true, workspace: WorkspaceContext.Create(), services: services)
        {
            Width = 900, Height = 600, CreateVoiceSource = () => { requested++; return voice; }
        };
        try
        {
            host.Serve(other.Controller);
            host.Serve(window.Controller);
            other.Show();
            window.Show();
            window.Activate();
            WaitUntil(() => services.Assistant.Ready && !window.BlocksTerminalInput, "Optional tools did not open.");
            Flush();
            var dock = window.Panels.rightDock;
            var original = window.settings.Current;
            var registry = window.CatalogUi.Registry;
            var context = window.InputUi.CommandContextNow();
            var ask = registry.Find(context, WorkspaceActionIds.AskAssistant)
                ?? throw new InvalidOperationException("Ask AL is missing by default.");
            var files = registry.Find(context, WorkspaceActionIds.Files)
                ?? throw new InvalidOperationException("Files is missing by default.");
            CheckTools(window, ask: true, files: true);
            CheckPrivacy();

            CheckToolCommands(window, other, original.Features, Apply);
            ContextSwitchChecks.Run(window, Apply);
            CompareViewChecks.Run(window, Apply);
            var filesAccess = window.Browser.Capture();
            var speechAccess = window.Options.Features.Capture(DesktopFeature.Stt);

            // Hide the selected tab. Neither selecting it again nor restoring the old layout can bring it back.
            dock.ShowPage(DockToolIds.Files);
            Require(dock.Current == DockToolIds.Files, "Cannot select Files before switching it off.");
            var saved = dock.Capture(WorkspaceDockSnapshot.DefaultWidth, visible: false);
            var noFiles = original.Features.With(DesktopFeature.Files, false);
            Apply(noFiles);
            Require(!files.Current(), "A previously listed Files command is still current.");
            dock.ShowPage(DockToolIds.Files);
            CheckTools(window, ask: true, files: false);
            dock.Restore(saved);
            CheckTools(window, ask: true, files: false);

            Wait(window.OpenAssistantDockAsync());
            Flush();
            Require(dock.Current == DockToolIds.Assistant, "Ask AL did not take the dock.");
            var neither = noFiles.With(DesktopFeature.AskAl, false);
            Apply(neither);
            Wait(services.Assistant.Closed);
            CheckTools(window, ask: false, files: false);
            Require(services.Assistant.Voice == speech, "Turning off Ask AL lost the standalone STT preferences.");
            Require(!ask.Current(), "A previously listed Ask AL command is still current.");
            Wait(ask.Execute());
            Wait(window.OpenAssistantDockAsync());
            Flush();
            Require(!window.AssistantUi.QuickAskVisible, "A stale action opened Ask AL.");
            CheckTools(window, ask: false, files: false);
            CheckPrivacy();

            // Asking by text works on its own. Turning off Ask AL closes an already open popup.
            var textOnly = noFiles.With(DesktopFeature.Stt, false);
            Apply(textOnly);
            WaitUntil(() => services.Assistant.Ready, "Ask AL did not reconnect.");
            Require(registry.Find(window.InputUi.CommandContextNow(), "voice.settings") is null,
                "Voice settings are offered while STT is off.");
            Wait(window.AssistantUi.OpenAssistantAsync());
            Flush();
            Require(window.AssistantUi.QuickAskVisible, "Turning off STT also disabled text questions.");
            Apply(textOnly.With(DesktopFeature.AskAl, false));
            Wait(services.Assistant.Closed);
            Require(!window.AssistantUi.QuickAskVisible, "Ask AL stayed open after being disabled.");
            CheckPrivacy();

            Apply(original.Features);
            WaitUntil(() => services.Assistant.Ready, "Ask AL did not return.");
            CheckTools(window, ask: true, files: true);
            Require(!filesAccess() && !speechAccess() && !files.Current() && !ask.Current(),
                "Re-enabling a feature revived a previously captured operation.");
            foreach (var id in new[] { DockToolIds.Files, DockToolIds.Assistant })
            {
                dock.ShowPage(id);
                Require(dock.Current == id, $"Could not select {id} after turning it back on.");
            }
            // The same layout in another project must not revive the source window's file operation.
            var projects = services.Stores.Projects();
            projects.Assign(window.Workspace.Id, project);
            Wait(window.SessionsUi.RefreshProjectsAsync());
            Require(window.SessionsUi.ProjectFor(window.Workspace.Id)?.Id == project, "No project for Files.");
            var fromExample = window.Browser.CaptureAccess();
            Require(fromExample(), "A fresh file operation must be available.");
            var next = projects.Create("Second project").Id;
            projects.Assign(window.Workspace.Id, next);
            Wait(window.SessionsUi.RefreshProjectsAsync());
            Require(window.SessionsUi.ProjectFor(window.Workspace.Id)?.Id == next && !fromExample(),
                "A file operation crossed a project boundary.");
            dock.Restore(saved);
            CheckTools(window, ask: true, files: true);
            CheckSavedFeatures(window, other, services.Assistant);
            Require(services.Assistant.Options.Ids.SequenceEqual([project]) &&
                AssistantOptions.Load().Ids.SequenceEqual([project]), "The selected project was lost.");
            Require(AssistantVoiceOptions.Load() == speech, "A feature change overwrote STT preferences.");
            CheckPrivacy();

            void Apply(DesktopFeatures features)
            {
                services.Preferences.Publish(original with { Features = features });
                Flush();
                Require(window.settings.Current.Features == features && other.settings.Current.Features == features,
                    "An open window missed a preference change.");
            }

            void Flush() => VisualConsistencyChecks.Flush(window);

            void CheckPrivacy()
            {
                Require(requested == 0 && voice.Starts == 0, "A preference change requested the microphone.");
                Require(!services.Assistant.Consent.Covers([project]), "A preference change granted sharing consent.");
            }
        }
        finally
        {
            try { Wait(other.CloseForRestoreRollbackAsync()); }
            finally { Wait(window.CloseForRestoreRollbackAsync()); }
        }
    }

    // Drive the settings controls as well as the delayed-work fixtures above. The editor saves
    // locally before broadcasting, so its own window can already have the new preference.
    private static void CheckSavedFeatures(TerminalWindow terminal, TerminalWindow editor, AssistantService assistant)
    {
        Wait(editor.Options.OpenSettingsTargetAsync(new("features")));
        VisualConsistencyChecks.Flush(editor);
        var original = editor.settings.Current.Features;
        foreach (var feature in Enum.GetValues<DesktopFeature>())
        {
            var toggle = editor.GetVisualDescendants().OfType<ToggleSwitch>().Single(t => t.Name == "Feature" + feature);
            Require(toggle.IsEffectivelyVisible && toggle.IsChecked == true, $"No default setting for {feature}.");
            var left = editor.Options.Features.Capture(feature);
            var right = terminal.Options.Features.Capture(feature);
            Toggle(false);
            if (feature == DesktopFeature.AskAl) Wait(assistant.Closed);
            Toggle(true);
            if (feature == DesktopFeature.AskAl) WaitUntil(() => assistant.Ready, "Assistant did not restart.");
            Require(!left() && !right(), $"An old {feature} target became valid after re-enabling.");

            void Toggle(bool enabled)
            {
                toggle.IsChecked = enabled;
                VisualConsistencyChecks.Flush(editor);
                var expected = original.With(feature, enabled);
                var saved = DesktopPreferencesStore.Open().Read();
                Require(saved.Message is null && saved.Preferences.Features == expected &&
                    editor.settings.Current.Features == expected && terminal.settings.Current.Features == expected,
                    $"Both windows and the saved value must agree on {feature}={enabled}.");
                Require(editor.Options.Features.Capture(feature)() == enabled &&
                    terminal.Options.Features.Capture(feature)() == enabled, $"Incorrect live state for {feature}.");
            }
        }
    }

    private static void CheckToolCommands(TerminalWindow first, TerminalWindow second,
        DesktopFeatures original, Action<DesktopFeatures> apply)
    {
        TerminalWindow[] windows = [first, second];
        (DesktopFeature Feature, string[] Ids)[] tools =
        [
            (DesktopFeature.Ports, ["tools.ports"]),
            (DesktopFeature.Recipes, ["tools.recipes.save", "tools.recipes.start"]),
            (DesktopFeature.OutputComparison, ["tools.diff"]),
            (DesktopFeature.TaskReview, ["tools.review"])
        ];
        WorkspaceCommand? Find(TerminalWindow owner, string id) =>
            owner.CatalogUi.Registry.Find(owner.InputUi.CommandContextNow(), id);

        foreach (var (feature, ids) in tools)
        {
            var cached = windows.SelectMany(w => ids.Select(id => Find(w, id) ??
                throw new InvalidOperationException($"Missing default command {id}."))).ToArray();
            Require(cached.All(c => c.Current()), $"{feature} commands should initially be current.");
            var other = first.Options.Features.Capture(DesktopFeature.Files);
            if (feature == DesktopFeature.Ports)
                first.parts.Tools.Ports.Watch.Start(5173, null);

            apply(original.With(feature, false));
            foreach (var owner in windows)
            {
                Require(ids.All(id => Find(owner, id) is null), $"{feature} remained in the palette.");
                Require(Find(owner, "tools.watch") is not null && Find(owner, "tools.diagnostics") is not null,
                    "Unrelated terminal tools disappeared.");
            }
            Require(cached.All(c => !c.Current()), $"{feature} kept a previously listed action.");
            Require(first.parts.Tools.Ports.Watch.Port is null, "A hidden port watch remained active.");

            apply(original);
            Require(other(), "An unrelated preference retired a valid file action.");
            Require(cached.All(c => !c.Current()), $"Enabling {feature} revived a stale action.");
            foreach (var owner in windows)
            {
                var catalog = owner.CatalogUi.Registry.Commands(owner.InputUi.CommandContextNow()).ToArray();
                Require(ids.All(id => catalog.Count(c => c.Id == id && c.Current()) == 1),
                    $"Expected one fresh command per {feature} operation.");
            }
        }
    }

    private static void CheckTools(TerminalWindow window, bool ask, bool files)
    {
        var commands = window.CatalogUi.Registry.Commands(window.InputUi.CommandContextNow()).ToArray();
        var dock = window.Panels.rightDock;
        var tabs = dock.Capture(WorkspaceDockSnapshot.DefaultWidth, visible: false).AllTabs();
        Require(window.statusBar.Ask.IsVisible == ask, "The Ask AL button ignored the feature switch.");
        Check(WorkspaceActionIds.AskAssistant, DockToolIds.Assistant, "Assistant", ask);
        Check(WorkspaceActionIds.Files, DockToolIds.Files, "Files", files);

        void Check(string command, string id, string variant, bool enabled)
        {
            var count = enabled ? 1 : 0;
            Require(commands.Count(item => item.Id == command) == count &&
                commands.Count(item => item.Id == "dock.show" && item.Variant == variant) == count,
                $"The palette has the wrong entries for {id}.");
            Require(dock.Tools.Count(tool => tool.Id == id) == count && tabs.Count(tab => tab == id) == count,
                $"The dock has the wrong tabs for {id}.");
            Require(enabled || !dock.Shows(id), $"The dock still shows the disabled tool {id}.");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
