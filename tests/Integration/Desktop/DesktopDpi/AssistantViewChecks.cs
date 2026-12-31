using AL.Agents;
using AL.Desktop;
using AL.Memory;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static SubstituteSessionHost;

internal static class AssistantViewChecks
{
    internal static void Run()
    {
        const string variable = "AL_SESSION_INSTANCE";
        var previous = Environment.GetEnvironmentVariable(variable);
        var instance = Guid.NewGuid();
        var service = AssistantService.Shared;
        Wait(service.Closed);
        Environment.SetEnvironmentVariable(variable, instance.ToString("D"));
        var memory = AssistantOptions.Root;
        var workspace = Path.GetDirectoryName(WorkspaceStorage.LastWorkspacePath())!;
        var agents = Path.GetDirectoryName(AgentProfileLocation.Resolve())!;
        try
        {
            Exercise(service);
            Wait(service.Closed);
        }
        catch
        {
            Console.Error.WriteLine($"Assistant fixtures retained at {memory}, {workspace} and {agents}");
            throw;
        }
        finally { Environment.SetEnvironmentVariable(variable, previous); }
        foreach (var root in new[] { memory, workspace, agents })
            if (Path.GetFileName(root) == instance.ToString("N") && Directory.Exists(root))
                Directory.Delete(root, true);
    }

    private static void Exercise(AssistantService service)
    {
        var catalog = WorkspaceStorage.Projects();
        var a = catalog.Create("Alpha").Id;
        var b = catalog.Create("Beta").Id;
        var source = new VoiceChecks.Speech();
        var window = new TerminalWindow(true) { Width = 1160, Height = 780, CreateVoiceSource = () => source };
        try
        {
            window.Show();
            window.Activate();
            ConnectedFixture.StopResizing(window);
            WaitUntil(() => !window.BlocksTerminalInput, "initial host check");
            var primary = new SessionInfo(Guid.NewGuid(), "pwsh", 12000, 1, 1, true, false);
            ConnectedFixture.SetCurrent(window.Controller, primary);
            window.RefreshInventory([primary], primary, connected: true);
            VisualConsistencyChecks.Flush(window);
            WaitUntil(() => service.Ready, "Assistant initialization");
            var profile = new AskProfile(Guid.NewGuid(), "fixture");
            var settings = new AssistantOptions([new(a, "Alpha", null, null), new(b, "Beta", null, null)], profile, 90, false);
            var initial = service.Options;
            Wait(service.SaveAsync(settings, initial));
            var stale = service.SaveAsync(AssistantOptions.Empty, initial);
            Wait(stale);
            Check(!stale.Result && service.Ready && service.Options == settings, "reject stale settings");
            var now = DateTimeOffset.UtcNow;
            Wait(service.Store.AppendAsync([
                new("old", a, now.AddHours(-13), "agent", "Outside range"),
                new("failure", a, now.AddHours(-3), "ci", "Failed", Worktree: "first", Operation: "suite", State: "failed"),
                new("retry", a, now.AddHours(-2), "ci", "Recovered", Worktree: "first", Operation: "suite", State: "passed"),
                new("other", a, now.AddHours(-1), "ci", "Other worktree", Worktree: "second", Operation: "suite", State: "failed"),
                new("ended", b, now.AddMinutes(-5), "agent", "Finished", State: "ended", ProfileId: Guid.NewGuid()),
                new("private", b, now.AddMinutes(-2), "decision", "Local decision", "UNSHARED_MARKER")
            ], default));
            window.Terminal.Focus();
            Press(Key.R, PhysicalKey.R, RawInputModifiers.Control | RawInputModifiers.Meta);
            WaitUntil(() => window.GetVisualDescendants().OfType<AssistantPanel>().Any(p => p.IsEffectivelyVisible),
                "Open AL via Ctrl+Win+R from a terminal");
            var panel = Find<AssistantPanel>("AssistantPanel");
            var question = Find<TextBox>("AssistantQuestion");
            var list = Find<ListBox>("AssistantSources");
            WaitUntil(() => question.IsFocused && list.ItemCount == 5, "12h scope and keyboard focus");
            Click("AssistantAttention");
            WaitUntil(() => list.ItemCount == 1, "Attention filters successful retries");
            Check(((ActivityItem)list.Items[0]!).Key == "other", "worktree isolation");
            Click("AssistantMemory");
            WaitUntil(() => list.ItemCount == 1 && ((ActivityItem)list.Items[0]!).Key == "private", "saved decision");
            Click("AssistantAsk");
            var calls = 0;
            IReadOnlyList<AskSource> packet = [];
            panel.Answer = (selected, prompt, evidence, token) =>
            {
                calls++;
                packet = evidence;
                return Task.FromResult(new AskAnswer("Dwa projekty [E1]", [evidence[0].Id]));
            };
            question.Text = "Co się działo?";
            Click("AssistantSubmit");
            WaitUntil(() => window.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "AssistantReviewAccept"),
                "first disclosure review");
            Check(calls == 0, "consent before provider");
            Click("AssistantReviewAccept");
            WaitUntil(() => panel.GetVisualDescendants().OfType<SelectableTextBlock>()
                .Any(label => label.Text == "Dwa projekty [E1]") && list.ItemCount == 1, "cited answer");
            var response = Find<SelectableTextBlock>("AssistantResponse");
            Check(calls == 1 && packet.Count == 4 && packet.Select(p => p.Project).Distinct().Count() == 2 &&
                !packet.Any(p => p.Text.Contains("UNSHARED_MARKER")), "private note and project coverage");
            Click("AssistantHandoff");
            WaitUntil(() => window.GetVisualDescendants().OfType<TextBox>()
                .Any(input => input.Text?.StartsWith("Goal: Co się działo?") == true &&
                    input.Text.Contains("Finished") && !input.Text.Contains("UNSHARED_MARKER")), "review only cited evidence");
            Press(Key.Escape, PhysicalKey.Escape);
            WaitUntil(() => !AlDialogHost.For(window).IsOpen, "cancel handoff");
            if (VoiceProcess.Installed)
            {
                Click("AssistantVoice");
                WaitUntil(() => question.Text == "Sprawdź błędy", "preview only in Ask");
                Press(Key.Escape, PhysicalKey.Escape);
                WaitUntil(() => !question.IsReadOnly && source.Cancelled, "cancel STT");
                Check(calls == 1 && string.IsNullOrEmpty(question.Text), "cancel restores the draft");
                Click("AssistantVoice");
                WaitUntil(() => question.Text == "Sprawdź błędy", "second STT preview");
                Press(Key.Enter, PhysicalKey.Enter);
                WaitUntil(() => calls == 2 && !question.IsReadOnly, "send final once");
                var button = Find<Button>("AssistantVoice");
                button.BringIntoView();
                VisualConsistencyChecks.Flush(window);
                var at = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
                window.MouseMove(at);
                window.MouseDown(at, MouseButton.Left);
                Check(button.IsPressed, $"STT pointer hit at {at}, bounds={button.Bounds}, hit={window.InputHitTest(at)}");
                WaitUntil(() => question.IsReadOnly && question.Text == "Sprawdź błędy", "hold for a draft");
                window.MouseUp(at, MouseButton.Left);
                WaitUntil(() => !question.IsReadOnly && question.Text == source.Final, "release finalizes a draft");
                Check(calls == 2, "hold never asks automatically");
            }
            var started = false;
            var cancelled = false;
            panel.Answer = async (_, _, _, token) =>
            {
                started = true;
                try { await Task.Delay(Timeout.Infinite, token); }
                finally { cancelled = token.IsCancellationRequested; }
                return new("Stale", []);
            };
            question.Text = "Next";
            Click("AssistantSubmit");
            WaitUntil(() => started, "question in flight");
            catalog.Delete(b);
            Wait(service.RefreshAsync(true));
            WaitUntil(() => cancelled && string.IsNullOrEmpty(question.Text) && string.IsNullOrEmpty(response.Text),
                "scope change clears pending disclosure");
            Check(service.Options.Ids.SequenceEqual([a]) && AssistantOptions.Load().Ids.SequenceEqual([a]),
                "deleted project authorization removed");
            Click("AssistantConfigure");
            WaitUntil(() => window.GetVisualDescendants().OfType<ComboBox>().Any(b => b.Name == "AskAccount"),
                "account picker and project settings");
            Find<ComboBox>("AskAccount").SelectedIndex = 0;
            Click("SaveAssistantSettings");
            WaitUntil(() => !AlDialogHost.For(window).IsOpen && service.Options.Profile is null, "switch to local only");
            Wait(service.Store.AppendAsync([new("late", a, now.AddMinutes(-11), "agent", "Late import")], default));
            question.Text = "Co się działo?";
            Click("AssistantSubmit");
            WaitUntil(() => response.Text?.Contains("Alpha") == true && response.Text.Contains("Late import"),
                "offline project summary");
            Click("AssistantActivity");
            Find<ComboBox>("AssistantPeriod").SelectedIndex = 5;
            WaitUntil(() => Find<Button>("AssistantMarkRead").IsVisible && list.ItemCount == 2, "catch-up with older items");
            Click("AssistantMarkRead");
            WaitUntil(() => window.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "AssistantReviewAccept"),
                "review confirmation");
            Wait(service.Store.AppendAsync([new("later", a, now.AddDays(-2), "agent", "Delayed import")], default));
            Click("AssistantReviewAccept");
            WaitUntil(() => list.ItemCount == 1 && ((ActivityItem)list.Items[0]!).Key == "later", "later arrival stays unread");
            Click("AssistantRemember");
            var link = Find<ComboBox>("AssistantDecisionSource");
            Check(link.ItemCount == 2, "only displayed evidence for this project");
            link.SelectedIndex = 1;
            Find<TextBox>("AssistantDecision").Text = "Use the delayed report";
            VisualConsistencyChecks.Flush(window);
            var save = window.GetVisualDescendants().OfType<Button>().Single(button =>
                WorkspaceButtonStyle.GetCaption(button.Content) == "Save decision");
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitUntil(() => !AlDialogHost.For(window).IsOpen && list.ItemCount == 2, "linked decision saved");
            Check(list.Items.OfType<ActivityItem>().Single(x => x.Kind == "decision").Target == "later", "decision source key");
            CheckImports(service, a);
            Console.WriteLine($"PASS Ask AL · 12h, two projects, retries, private notes, preview, sources, revocation · STT {VoiceProcess.Installed}");
        }
        finally { Wait(window.CloseForRestoreRollbackAsync()); }

        T Find<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        void Click(string name)
        {
            Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            VisualConsistencyChecks.Flush(window);
        }
        void Press(Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            window.KeyPress(key, modifiers, physical, "");
            window.KeyRelease(key, modifiers, physical, "");
            VisualConsistencyChecks.Flush(window);
        }
    }

    private static void CheckImports(AssistantService service, Guid first)
    {
        var catalog = WorkspaceStorage.Projects();
        var runs = AgentRunStore.OpenDefault();
        var second = catalog.Create("Reports").Id;
        var denied = catalog.Create("Outside scope").Id;
        var now = DateTimeOffset.UtcNow;
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var original = Guid.NewGuid();
        var root = Directory.CreateDirectory(Path.Combine(AssistantOptions.Root, "reports")).FullName;
        foreach (var project in new[] { first, second, denied })
        {
            var workspace = Guid.NewGuid();
            catalog.Assign(workspace, project);
            var run = new AgentRun(project == first ? original : Guid.NewGuid(), project == first ? "codex" : "claude",
                project == first ? ids[0] : ids[1], Path.Combine(root, "HIDDEN_FOLDER"), 1234, now.UtcTicks,
                now.AddHours(-2), [], Ended: now.AddHours(-1), End: AgentRunEnd.Exited);
            WorkspaceStorage.RunWorkspaces().Assign(run.Id, workspace);
            runs.Save(run);
            if (project == first) catalog.Assign(workspace, denied);
            if (project == denied) catalog.Assign(workspace, first);
        }
        var hash = new string('b', 40);
        File.WriteAllText(Path.Combine(root, "result.json"), $$"""
            {"mode":"full","commit":"{{hash}}","tree":"{{hash}}","passed":false,
             "finished":"{{now.AddMinutes(-14):O}}","log":"NEVER_IMPORT"}
            """);
        var options = new AssistantOptions([new(first, "Alpha", null, null), new(second, "Reports", null, root)],
            null, 90, false);
        Wait(service.SaveAsync(options, service.Options));
        Wait(service.RefreshAsync(true));
        Wait(service.RefreshAsync(true));
        var result = service.Store.QueryAsync(new([first, second], now.AddHours(-12), now), default);
        Wait(result);
        var rows = result.Result.Items;
        var imported = rows.Where(row => row.Kind == "agent" && row.SessionId.HasValue).ToArray();
        Check(imported.Length == 4 && imported.Where(row => row.ProjectId == first).All(row => row.SessionId == original) &&
            imported.Select(row => row.ProfileId).ToHashSet().SetEquals(ids.Select(id => (Guid?)id)), "run origin and account identity");
        Check(rows.Count(row => row.Kind == "ci" && row.Target == hash && row.ProjectId == second) == 1 &&
            !rows.Any(row => row.Detail.Contains("HIDDEN_FOLDER") || row.Detail.Contains("NEVER_IMPORT")),
            "idempotent import of CI metadata and ended agents");
        runs.Delete([original]);
        Wait(service.ForgetRunsAsync([original]));
        var missing = service.Store.FindAsync(first, $"agent/{original:N}/end", default);
        Wait(missing);
        Check(missing.Result is null, "removed run unavailable");
    }

    private static void Wait(Task task)
    {
        WaitUntil(() => task.IsCompleted, "Assistant operation");
        task.GetAwaiter().GetResult();
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("Assistant: " + stage);
    }
}
