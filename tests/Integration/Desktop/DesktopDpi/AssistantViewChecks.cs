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
using static AssistantInteraction;
using static SubstituteSessionHost;

internal static class AssistantViewChecks
{
    internal static void Run()
    {
        const string variable = "AL_SESSION_INSTANCE";
        var previous = Environment.GetEnvironmentVariable(variable);
        var instance = Guid.NewGuid();
        var service = TestApplication.Services.Assistant;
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
        var source = new VoiceChecks.Speech();
        var window = new TerminalWindow(true) { Width = 1160, Height = 780, CreateVoiceSource = () => source };
        try
        {
            window.Show();
            window.Activate();
            WaitUntil(() => !window.BlocksTerminalInput, "initial host check");
            var primary = new SessionInfo(Guid.NewGuid(), "pwsh", 12000, 1, 1, true, false);
            ConnectedFixture.ShowScreen(window, primary);
            VisualConsistencyChecks.Flush(window);
            WaitUntil(() => service.Ready, "Assistant initialization");
            AssistantLaunchChecks.Run(window, service, source);
            var a = catalog.Load().Projects.Single(p => p.Name == "Alpha").Id;
            var b = catalog.Create("Beta").Id;
            // Exercise typing, double tap and push-to-talk with auto-start disabled.
            Wait(service.SaveVoiceAsync(service.Voice with { ListenOnOpen = false }, service.Voice));
            window.Terminal.Focus();
            FromPalette("STT settings");
            WaitUntil(() => AlDialogHost.For(window).IsOpen && window.GetVisualDescendants().OfType<ComboBox>()
                .Any(b => b.Name == "VoiceDevice" && b.IsEffectivelyVisible), "STT device from command palette");
            VisualConsistencyChecks.Flush(window);
            Check(Find<ComboBox>("VoiceDevice").SelectedIndex == 0 &&
                Find<Button>("VoiceBenchmark").IsEnabled == VoiceProcess.Installed, "Auto and benchmark availability");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "stt-device");
            Press(Key.Escape, PhysicalKey.Escape);
            WaitUntil(() => !AlDialogHost.For(window).IsOpen, "close device settings");
            window.Terminal.Focus();
            FromPalette("Ask AL");
            var quick = Find<QuickAskSurface>("QuickAsk");
            WaitUntil(() => quick.IsVisible && Find<Button>("AssistantSetup").IsEffectivelyVisible, "first use via palette");
            Check(!Find<Button>("QuickAskChanges").IsEffectivelyVisible, "no prompts before project selection");
            Click("AssistantSetup");
            WaitUntil(() => AlDialogHost.For(window).IsOpen, "choose projects from the popup");
            Press(Key.Escape, PhysicalKey.Escape);
            WaitUntil(() => !AlDialogHost.For(window).IsOpen && quick.IsVisible, "setup cancellation leaves Ask AL open");
            Press(Key.Escape, PhysicalKey.Escape);
            Check(!quick.IsVisible, "dismiss first use");
            var profile = new AskProfile(Guid.NewGuid(), "fixture");
            var settings = new AssistantOptions([new(a, "Alpha", null, null), new(b, "Beta", null, null)], profile, 90, false);
            var initial = service.Options;
            Wait(service.SaveAsync(settings, initial, []));
            var stale = service.SaveAsync(AssistantOptions.Empty, initial, []);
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
            var before = window.Terminal.Bounds.Size;
            Press(Key.R, PhysicalKey.R, RawInputModifiers.Control | RawInputModifiers.Meta);
            WaitUntil(() => window.GetVisualDescendants().OfType<AssistantPanel>().Any(p => p.IsEffectivelyVisible),
                "Open AL via Ctrl+Win+R from a terminal");
            var panel = Find<AssistantPanel>("AssistantPanel");
            var cues = new List<AssistantCue>();
            panel.PlayCue = (cue, _) => cues.Add(cue);
            var question = Find<TextBox>("AssistantQuestion");
            var list = Find<ListBox>("AssistantSources");
            WaitUntil(() => question.IsFocused && list.ItemCount == 5, "12h scope and keyboard focus");
            Check(quick.IsEffectivelyVisible && window.Terminal.Bounds.Size == before &&
                window.BlocksTerminalInput && !list.IsEffectivelyVisible, "floating card does not resize terminal");
            Check(quick.Bounds.Bottom < window.Bounds.Height &&
                Math.Abs(quick.Bounds.Center.X - ((Control)quick.Parent!).Bounds.Width / 2) <= 1 &&
                Math.Abs(quick.Bounds.Width - ((Control)quick.Parent!).Bounds.Width * .8) <= 1,
                "Ask AL spans the lower center of the window");
            WaitForPopup(window, quick);
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "quick-ask");
            var scope = Find<ComboBox>("AssistantProject");
            Check(scope.ItemCount == 4 && scope.SelectedIndex == 0, "all, two projects and Global");
            question.Text = "/volume 35";
            Click("AssistantSubmit");
            Check(Find<TextBlock>("AskInputHint").Text!.Contains("Switch to Global") && !AlDialogHost.For(window).IsOpen,
                "local commands never become provider prompts in project mode");
            question.Text = "";
            scope.SelectedIndex = 3;
            VisualConsistencyChecks.Flush(window);
            Check(list.ItemCount == 0 && !Find<Button>("QuickAskWaiting").IsEffectivelyVisible &&
                !Find<ComboBox>("AssistantPeriod").IsEffectivelyVisible, "Global hides project data and history filters");
            scope.SelectedIndex = 0;
            WaitUntil(() => list.ItemCount == 5, "back to enabled projects");
            Click("QuickAskWaiting");
            WaitUntil(() => question.Text == "" && Find<TextBlock>("AssistantLastQuestion").IsVisible, "waiting shortcut");
            Check(Find<Button>("QuickAskChanges").IsEffectivelyVisible, "empty wait list keeps the other quick prompt");
            question.Text = "Unsent draft";
            Press(Key.Escape, PhysicalKey.Escape);
            Check(!quick.IsVisible && window.Terminal.IsFocused && !window.BlocksTerminalInput, "Esc restores terminal focus");
            var reduced = AppearanceResolver.Resolve(TerminalTheme.Carbon, new AppearanceChoices(null, null, true),
                DesktopFontCatalog.Installed.UiFamilies, DesktopFontCatalog.Installed.TerminalFamilies);
            quick.ApplyAppearance(reduced);
            Click("QuickAskLauncher");
            Check(quick.IsVisible && question.Text == "Unsent draft", "reopen draft");
            Check(quick.RenderTransform is null, "reduced effects skips the slide");
            window.Width = 450;
            window.Height = 365;
            VisualConsistencyChecks.Flush(window);
            Check(quick.Bounds.Width <= window.ClientSize.Width && quick.Bounds.Height <= window.ClientSize.Height &&
                quick.Bounds.Left >= 0 && quick.Bounds.Top >= 0, "narrow window");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "quick-narrow");
            quick.ApplyAppearance(reduced with { ReducedEffects = false });
            window.Width = 1160;
            window.Height = 780;
            VisualConsistencyChecks.Flush(window);
            Click("QuickAskDock");
            WaitUntil(() => !quick.IsVisible && list.IsEffectivelyVisible && question.IsFocused, "transfer to panel");
            Check(question.Text == "Unsent draft" && Find<TextBox>("AssistantQuestion") == question, "one editor");
            question.Text = "";
            Click("AssistantAttention");
            WaitUntil(() => list.ItemCount == 1, "Attention filters successful retries");
            Check(((ActivityItem)list.Items[0]!).Key == "other", "worktree isolation");
            Click("AssistantMemory");
            WaitUntil(() => list.ItemCount == 1 && ((ActivityItem)list.Items[0]!).Key == "private", "saved decision");
            Click("AssistantAsk");
            Click("AssistantFloat");
            WaitUntil(() => quick.IsVisible && question.IsFocused, "pop out");
            var calls = 0;
            var sentQuestion = "";
            IReadOnlyList<AskSource> packet = [];
            panel.Answer = (permit, token) =>
            {
                calls++;
                sentQuestion = permit.Question;
                packet = permit.Sources;
                return Task.FromResult(new AskAnswer("Dwa projekty [E1]", [permit.Sources[0].Id]));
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
            WaitForPopup(window, quick);
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "quick-answer");
            Click("QuickAskSources");
            WaitUntil(() => !quick.IsVisible && response.IsEffectivelyVisible && list.IsEffectivelyVisible, "sources in panel");
            Check(list.ItemCount == 1 && calls == 1 && response.Text == "Dwa projekty [E1]", "move preserves the answer");
            Click("AssistantHandoff");
            WaitUntil(() => window.GetVisualDescendants().OfType<TextBox>()
                .Any(input => input.Text?.StartsWith("Goal: Co się działo?") == true &&
                    input.Text.Contains("Finished") && !input.Text.Contains("UNSHARED_MARKER")), "review only cited evidence");
            Press(Key.Escape, PhysicalKey.Escape);
            WaitUntil(() => !AlDialogHost.For(window).IsOpen, "cancel handoff");
            Click("AssistantFloat");
            WaitUntil(() => question.IsFocused && quick.IsVisible, "question in floating card");
            question.Text = "A co z drugim?";
            Press(Key.Enter, PhysicalKey.Enter);
            WaitUntil(() => AlDialogHost.For(window).IsOpen, "Enter reviews even previously approved projects");
            Check(calls == 1, "no follow-up sent yet");
            Click("AssistantReviewAccept");
            WaitUntil(() => calls == 2 && string.IsNullOrEmpty(question.Text), "follow-up");
            Check(sentQuestion.Contains("Co się działo?") && sentQuestion.Contains("A co z drugim?") &&
                !sentQuestion.Contains("Dwa projekty"), "one prior question, no model output");
            Find<CheckBox>("AssistantFollowUp").IsChecked = false;
            Check(question.Watermark == "Ask AL…", "opt out of follow-up");
            if (VoiceProcess.Installed)
            {
                Click("AssistantVoice");
                WaitUntil(() => question.Text == "Sprawdź błędy", "preview only in Ask");
                Press(Key.Escape, PhysicalKey.Escape);
                WaitUntil(() => !question.IsReadOnly && source.Cancelled, "cancel STT");
                Check(calls == 2 && string.IsNullOrEmpty(question.Text) && quick.IsVisible, "cancel restores the draft");
                Click("AssistantVoice");
                WaitUntil(() => question.Text == "Sprawdź błędy", "second STT preview");
                Press(Key.Enter, PhysicalKey.Enter);
                WaitUntil(() => AlDialogHost.For(window).IsOpen, "Enter waits for FINAL and reviews it");
                Check(calls == 2, "voice review is not implicit approval");
                Click("AssistantReviewAccept");
                WaitUntil(() => calls == 3 && !question.IsReadOnly && Find<Button>("AssistantVoice").IsEffectivelyEnabled,
                    "send final once and return to the editor");
                Check(sentQuestion == source.Final, "fresh request without prior question");
                var button = Find<Button>("AssistantVoice");
                WaitForPopup(window, quick);
                button.BringIntoView();
                VisualConsistencyChecks.Flush(window);
                var at = PointAt(window, button);
                VisualConsistencyChecks.Flush(window);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                window.MouseDown(at, MouseButton.Left);
                Check(button.IsPressed, $"STT pointer hit at {at}, bounds={button.Bounds}, hit={window.InputHitTest(at)}");
                WaitUntil(() => question.IsReadOnly && question.Text == "Sprawdź błędy", "hold for a draft");
                window.MouseUp(at, MouseButton.Left);
                WaitUntil(() => !question.IsReadOnly && question.Text == source.Final, "release finalizes a draft");
                Check(calls == 3, "holding the microphone never asks automatically");
                question.Text = "";
                Press(Key.Escape, PhysicalKey.Escape);
                window.KeyPress(Key.R, RawInputModifiers.Control | RawInputModifiers.Meta, PhysicalKey.R, "");
                WaitUntil(() => Find<ProgressBar>("AskVoiceActivation").IsEffectivelyVisible, "hold progress");
                WaitUntil(() => question.IsReadOnly && question.Text == "Sprawdź błędy", "shortcut hold starts recording");
                Check(Find<VoiceMeter>("QuickAskMeter") is { IsEffectivelyVisible: true, Level: > 0 }, "live voice meter");
                window.KeyRelease(Key.R, RawInputModifiers.None, PhysicalKey.R, "");
                WaitUntil(() => !question.IsReadOnly && question.Text == source.Final, "shortcut release finalizes draft");
                Check(calls == 3 && quick.IsVisible, "shortcut release keeps prompt local");
                AssistantVoiceViewChecks.Run(window, service, source, cues, question, panel, quick, () => calls);
            }
            Click("QuickAskNew");
            Check(!response.IsEffectivelyVisible && !Find<CheckBox>("AssistantFollowUp").IsVisible &&
                question.IsFocused, "new question clears the answer and returns focus");
            var pending = new TaskCompletionSource<AskAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
            var waiting = false;
            panel.Answer = (_, token) =>
            {
                waiting = true;
                return pending.Task.WaitAsync(token);
            };
            question.Text = "Background answer";
            Click("AssistantSubmit");
            WaitUntil(() => waiting, "background request started");
            Click("QuickAskClose");
            Check(!quick.IsVisible && window.Terminal.IsFocused, "work in terminal while answer is pending");
            var launcher = Find<Button>("QuickAskLauncher");
            Check(launcher.Content as string == "Ask AL …", "hidden question remains visible on the launcher");
            pending.SetResult(new("Answer ready [E1]", ["E1"]));
            WaitUntil(() => response.Text == "Answer ready [E1]", "background answer");
            Check(!quick.IsVisible && window.Terminal.IsFocused, "result never steals terminal focus");
            Check(launcher.Content as string == "Ask AL ✓", "unread answer on the launcher");
            Click("QuickAskLauncher");
            Check(launcher.Content as string == "Ask AL", "reading the answer clears the launcher");
            Check(!question.IsReadOnly && response.IsEffectivelyVisible, "reopen answer without starting STT");
            Click("QuickAskNew");
            var started = false;
            var cancelled = false;
            panel.Answer = async (_, token) =>
            {
                started = true;
                try { await Task.Delay(Timeout.Infinite, token); }
                finally { cancelled = token.IsCancellationRequested; }
                return new("Stale", []);
            };
            question.Text = "Next";
            Click("AssistantSubmit");
            WaitUntil(() => started, "question in flight");
            Click("QuickAskDock");
            Check(!cancelled && !quick.IsVisible && question.Text == "Next", "in-flight request survives move");
            Check(Find<BusyIndicator>("QuickAskProgress").IsEffectivelyVisible,
                "provider progress moves with the editor into the dock");
            catalog.Delete(b);
            Wait(service.RefreshAsync(true));
            WaitUntil(() => cancelled && string.IsNullOrEmpty(question.Text) && string.IsNullOrEmpty(response.Text),
                "scope change clears pending disclosure");
            Check(service.Options.Ids.SequenceEqual([a]) && AssistantOptions.Load().Ids.SequenceEqual([a]),
                "deleted project authorization removed");
            Click("AssistantConfigure");
            WaitUntil(() => window.GetVisualDescendants().OfType<ComboBox>().Any(b => b.Name == "AskAccount"),
                "account picker and project settings");
            Find<TabControl>("AssistantSettingsPages").SelectedIndex = 2;
            VisualConsistencyChecks.Flush(window);
            Check(Find<TextBlock>("PrivacyActivity").Text!.Contains($"{service.Options.Days} days") &&
                Find<TextBlock>("PrivacyArchives").Text!.Contains("24 hours") &&
                Find<TextBlock>("PrivacyRuns").Text!.Contains("500") &&
                Find<TextBlock>("PrivacyVoice").IsEffectivelyVisible, "privacy tab describes saved limits and sharing");
            Find<TabControl>("AssistantSettingsPages").SelectedIndex = 1;
            VisualConsistencyChecks.Flush(window);
            Check(Find<TextBlock>("AskVoiceSharing").Text == SharingPolicy.WithoutPreview("the saved account"),
                "voice settings say what the chosen account gets without a preview");
            Find<TabControl>("AssistantSettingsPages").SelectedIndex = 0;
            VisualConsistencyChecks.Flush(window);
            Find<ComboBox>("AskAccount").SelectedIndex = 0;
            var days = Find<TextBox>("AssistantRetentionDays");
            var originalDays = days.Text;
            days.Text = "1";
            Click("SaveAssistantSettings");
            var feedback = Find<TextBlock>("AssistantSaveFeedback");
            Check(feedback.Text!.Contains("Select Save again"), $"shortening retention needs confirmation ({feedback.Text})");
            var project = window.GetVisualDescendants().OfType<CheckBox>().Single(x => x.Content as string == "Alpha");
            project.IsChecked = false;
            Click("SaveAssistantSettings");
            Check(feedback.Text!.Contains("saved decisions") && service.Options.Ids.Contains(a),
                $"retention confirmation does not authorize deleting a project ({feedback.Text})");
            project.IsChecked = true;
            days.Text = originalDays;
            Find<TabControl>("AssistantSettingsPages").SelectedIndex = 1;
            VisualConsistencyChecks.Flush(window);
            Check(Find<TextBlock>("AskVoiceSharing").Text == SharingPolicy.WithoutPreview(null),
                "Local only sends nothing");
            Find<CheckBox>("AskVoiceListenOnOpen").IsChecked = true;
            Find<CheckBox>("AskVoiceWarm").IsChecked = false;
            Find<ComboBox>("VoiceDevice").SelectedIndex = 2;
            Check(Find<CheckBox>("VoiceFallback").IsVisible, "GPU offers CPU fallback");
            Find<CheckBox>("VoiceFallback").IsChecked = false;
            Find<ComboBox>("AskVoiceIdle").SelectedItem = 120;
            Check(!Find<ComboBox>("AskVoiceIdle").IsEnabled, "idle timeout disabled with warm model off");
            Find<ComboBox>("AskVoiceHold").SelectedItem = 1000;
            Find<ComboBox>("AskVoicePause").SelectedItem = 2000;
            Find<ComboBox>("AskVoiceVolume").SelectedItem = 50;
            Click("SaveAssistantSettings");
            WaitUntil(() => !AlDialogHost.For(window).IsOpen && service.Options.Profile is null, "switch to local only");
            Check(AssistantVoiceOptions.Load() is { HoldMs: 1000, PauseMs: 2000, Volume: 50, Warm: false, ListenOnOpen: true,
                Device: VoiceDevice.GPU, Fallback: false, IdleSeconds: 120 },
                "voice preferences persisted");
            Wait(service.Store.AppendAsync([new("late", a, now.AddMinutes(-11), "agent", "Late import")], default));
            question.Text = "Co się działo?";
            Click("AssistantSubmit");
            WaitUntil(() => response.Text?.Contains("Alpha") == true && response.Text.Contains("Late import"),
                "offline project summary");
            Click("AssistantFloat");
            Click("QuickAskNew");
            Find<ComboBox>("AssistantProject").SelectedIndex = 1;
            Click("QuickAskChanges");
            WaitUntil(() => response.Text?.Contains("Alpha") == true && Find<Button>("QuickAskSources").IsEffectivelyVisible,
                "quick summary for one project without a provider");
            var outside = window.Terminal.TranslatePoint(new Point(20, 30), window)!.Value;
            window.MouseMove(outside);
            var hit = window.InputHitTest(outside);
            window.MouseDown(outside, MouseButton.Left);
            window.MouseUp(outside, MouseButton.Left);
            VisualConsistencyChecks.Flush(window);
            Check(!quick.IsVisible && window.Terminal.IsFocused,
                $"outside click at {outside} hit {hit}, visible={quick.IsVisible}, focus={window.FocusManager?.GetFocusedElement()}");
            FromPalette("Open Ask AL in right dock");
            WaitUntil(() => !quick.IsVisible && question.IsFocused && list.IsEffectivelyVisible, "direct palette dock command");
            Check(response.Text?.Contains("Alpha") == true, "the local answer survives the change of view");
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
            Console.WriteLine("PASS Quick Ask launch, size, focus, dock transfer, pending request, consent and follow-up");
            Console.WriteLine($"PASS Ask AL · 12h, two projects, retries, private notes, preview, sources, revocation · STT {VoiceProcess.Installed}");
        }
        finally { Wait(window.CloseForRestoreRollbackAsync()); }

        T Find<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        void FromPalette(string command)
        {
            Press(Key.P, PhysicalKey.P, RawInputModifiers.Control | RawInputModifiers.Shift);
            var search = Find<TextBox>("PaletteInput");
            WaitUntil(() => search.IsFocused, "open command palette");
            search.Text = command;
            VisualConsistencyChecks.Flush(window);
            Press(Key.Enter, PhysicalKey.Enter);
        }
        void Click(string name)
        {
            var button = Find<Button>(name);
            Check(button.IsEffectivelyVisible && button.IsEnabled, "visible button " + name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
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
        Wait(service.SaveAsync(options, service.Options, []));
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
}
