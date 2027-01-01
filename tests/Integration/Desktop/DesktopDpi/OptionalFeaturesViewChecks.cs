using AL.Agents;
using AL.Desktop;
using AL.Workspaces;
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
                Path.GetDirectoryName(AgentProfileLocation.Resolve())!];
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
        Console.WriteLine("PASS switching Files, Ask AL and STT in an open window keeps selection, commands and consent in sync");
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
        try
        {
            host.Serve(window.Controller);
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
            foreach (var id in new[] { DockToolIds.Files, DockToolIds.Assistant })
            {
                dock.ShowPage(id);
                Require(dock.Current == id, $"Could not select {id} after turning it back on.");
            }
            Require(services.Assistant.Options.Ids.SequenceEqual([project]) &&
                AssistantOptions.Load().Ids.SequenceEqual([project]), "The selected project was lost.");
            Require(AssistantVoiceOptions.Load() == speech, "A feature change overwrote STT preferences.");
            CheckPrivacy();

            void Apply(DesktopFeatures features)
            {
                services.Preferences.Publish(original with { Features = features });
                Flush();
                Require(window.settings.Current.Features == features, "The open window missed a preference change.");
            }

            void Flush() => VisualConsistencyChecks.Flush(window);

            void CheckPrivacy()
            {
                Require(requested == 0 && voice.Starts == 0, "A preference change requested the microphone.");
                Require(!services.Assistant.Consent.Covers([project]), "A preference change granted sharing consent.");
            }
        }
        finally { Wait(window.CloseForRestoreRollbackAsync()); }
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
