using AL.Agents;
using AL.Desktop;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static SubstituteSessionHost;

internal static class FilesAssistantChecks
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
            try { Exercise(services, Directory.CreateDirectory(Path.Combine(roots[0], "inputs")).FullName); }
            finally
            {
                Wait(services.Assistant.EndAsync());
                services.Voice.Dispose();
            }
        }
        catch
        {
            Console.Error.WriteLine($"Files assistant fixtures retained at {string.Join(", ", roots)}");
            throw;
        }
        finally { Environment.SetEnvironmentVariable(variable, previous); }
        foreach (var root in roots)
            if (Path.GetFileName(root) == instance.ToString("N") && Directory.Exists(root))
                Directory.Delete(root, true);
        Console.WriteLine("PASS Files opens only an approved, current Global draft without listening, sharing or replacing work");
    }

    private static void Exercise(AppServices services, string folder)
    {
        var path = Path.Combine(folder, "input.txt");
        File.WriteAllText(path, "fixture excerpt");
        var project = services.Stores.Projects().Create("Example").Id;
        new AssistantOptions([new(project, "Example", null, null)], new(Guid.NewGuid(), "fixture"), 90, false).Save();
        new AssistantVoiceOptions { ListenOnOpen = true, Sounds = false, Warm = false }.Save();
        var requested = 0;
        var sent = 0;
        using var host = new SubstituteSessionHost();
        var window = new TerminalWindow(diagnostic: true, workspace: WorkspaceContext.Create(), services: services)
        {
            Width = 1080, Height = 670,
            CreateVoiceSource = () => { requested++; return new VoiceChecks.Speech { Refuse = true }; }
        };
        var dialogs = AlDialogHost.For(window);
        try
        {
            host.Serve(window.Controller);
            window.Show();
            window.Activate();
            WaitUntil(() => services.Assistant.Ready && !window.BlocksTerminalInput, "Files assistant window did not open.");
            ConnectedFixture.ShowEmptyScreen(window).Terminal.Focus();
            // The opposite panel would otherwise enumerate the user's home directory.
            var panels = window.Browser.View.GetVisualDescendants().OfType<FilePanel>().ToArray();
            Require(panels.Length == 2, "Both file panels are required.");
            foreach (var side in panels) side.Show(LocalFiles.Read(folder), path);
            var ask = window.AssistantUi;
            var panel = ask.assistant ?? throw new InvalidOperationException("Missing Ask AL editor.");
            panel.Answer = (_, _) => { sent++; return Task.FromResult(new AskAnswer("Unexpected send", [])); };
            ShowFiles();
            var cancelled = Review(Explain());
            Click("Cancel");
            Wait(cancelled.Request);
            Require(window.ShowingFiles && !ask.QuickAskVisible, "Cancelling the file review left Files.");

            var stale = Explain();
            var revoked = Review(stale);
            var original = window.settings.Current;
            services.Preferences.Publish(original with { Features = original.Features.With(DesktopFeature.AskAl, false) });
            Flush();
            Wait(services.Assistant.Closed);
            services.Preferences.Publish(original);
            WaitUntil(() => services.Assistant.Ready, "Assistant did not restart.");
            Flush();
            if (dialogs.IsOpen) Click("Open draft");
            Wait(revoked.Request);
            Require(!stale.Current() && window.ShowingFiles && !ask.QuickAskVisible,
                "Re-enabling Ask AL revived a pending file review.");

            var accepted = Review(Explain());
            File.WriteAllText(path, "unreviewed replacement");
            Click("Open draft");
            Wait(accepted.Request);
            Flush();
            Require(ask.QuickAskVisible && !window.ShowingFiles,
                $"No Ask AL popup after approval. Last notice: {window.Notices.History.FirstOrDefault()?.Text}");
            var question = Find<TextBox>("AssistantQuestion");
            Require(question.Text == accepted.Text && Find<ComboBox>("AssistantProject").SelectedItem is MemoryProject scope &&
                scope.Id == Guid.Empty && scope.Name.StartsWith("Global", StringComparison.Ordinal),
                "Ask AL must show the exact approved excerpt, without project evidence.");

            question.Text = "keep my unsent work";
            ask.DismissQuickAsk();
            Flush();
            ShowFiles();
            var second = Review(Explain(), "unreviewed replacement");
            Click("Open draft");
            Wait(second.Request);
            Flush();
            Require(!ask.QuickAskVisible && window.ShowingFiles && question.Text == "keep my unsent work",
                "The second file replaced an unsent draft.");
            Require(requested == 0 && sent == 0 && !services.Assistant.Consent.Covers([project]),
                "A Files action activated the microphone, contacted a provider or granted project consent.");
        }
        finally
        {
            if (dialogs.IsOpen) dialogs.Cancel();
            Wait(window.CloseForRestoreRollbackAsync());
        }

        void ShowFiles()
        {
            window.Browser.Reveal(folder, path);
            WaitUntil(() => window.ShowingFiles && !window.Browser.View.Busy &&
                window.Browser.View.Context.Row?.Path == path, "The file selection did not load.");
            Flush();
        }

        WorkspaceCommand Explain() => window.FileTools.CommandsForFiles().Single(command => command.Id == "files.explain");
        void Flush() => VisualConsistencyChecks.Flush(window);
        T Find<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        IEnumerable<T> Shown<T>() where T : Control => dialogs.Surface?.GetVisualDescendants().OfType<T>() ?? [];

        (Task Request, string Text) Review(WorkspaceCommand command, string expected = "fixture excerpt")
        {
            Require(command.Current(), "The file command was already stale.");
            var pending = command.Execute();
            WaitUntil(() => dialogs.IsOpen || pending.IsCompleted, "The file review did not open.");
            Flush();
            Require(dialogs.IsOpen, $"No review. Last notice: {window.Notices.History.FirstOrDefault()?.Text}");
            var text = Shown<TextBox>().Single(box => box.IsReadOnly).Text;
            Require(text?.Contains(expected, StringComparison.Ordinal) == true && !window.AssistantUi.QuickAskVisible,
                "The excerpt must be shown before opening Ask AL.");
            return (pending, text!);
        }

        void Click(string label)
        {
            var button = Shown<Button>().Single(control => Equals(control.Content, label));
            Require(button.IsEnabled, $"Inactive file review control {label}.");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush();
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
