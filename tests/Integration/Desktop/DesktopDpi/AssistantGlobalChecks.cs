using AL.Desktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static AssistantInteraction;
using static SubstituteSessionHost;

internal static class AssistantGlobalChecks
{
    internal static void Run(TerminalWindow window, AssistantService service, TextBox question, VoiceChecks.Speech source)
    {
        T Find<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        void Click(string name)
        {
            var button = Find<Button>(name);
            Check(button.IsEffectivelyVisible && button.IsEnabled, "available Global control " + name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            VisualConsistencyChecks.Flush(window);
        }
        void Review() => WaitUntil(() => window.GetVisualDescendants().OfType<Button>()
            .Any(b => b.Name == "AssistantReviewAccept"), "review before action");

        var panel = Find<AssistantPanel>("AssistantPanel");
        var scope = Find<ComboBox>("AssistantProject");
        var dialogs = AlDialogHost.For(window);
        void Enter(RawInputModifiers modifiers)
        {
            question.Focus();
            window.KeyPress(Key.Enter, modifiers, PhysicalKey.Enter, "");
            window.KeyRelease(Key.Enter, modifiers, PhysicalKey.Enter, "");
            VisualConsistencyChecks.Flush(window);
        }
        var saved = service.Options;
        var voice = service.Voice;
        var draft = question.Text;
        var original = panel.Answer;
        var calls = 0;
        var lastSent = "";
        var longAnswer = string.Join("\n", Enumerable.Range(1, 60).Select(i => $"{i:00}  Verification of the local workspace."));
        panel.Answer = (permit, _) =>
        {
            Check(permit.IsGlobal && permit.Sources.IsEmpty && !permit.NeedsPreview, "only an authorized Global question");
            calls++;
            lastSent = permit.Question;
            return Task.FromResult(new AskAnswer(calls == 1 ? "/volume 93" : longAnswer, []));
        };
        try
        {
            Check(scope.ItemCount == 1 && scope.SelectedItem!.ToString()!.Contains("Global") &&
                !Find<ComboBox>("AssistantPeriod").IsEffectivelyVisible, "Global available before first project");
            question.Text = "Ustaw głośność na 37%.";
            Click("AssistantSubmit");
            Review();
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            WaitUntil(() => !dialogs.IsOpen && question.IsFocused, "decline local settings");
            Check(service.Voice == voice && calls == 0, "review cancellation keeps original settings");
            Click("AssistantSubmit");
            Review();
            Click("AssistantReviewAccept");
            WaitUntil(() => service.Voice.Volume == 37 && string.IsNullOrEmpty(question.Text), "confirm local volume");
            Check(calls == 0, "local commands work without a provider");

            question.Text = draft;
            Wait(service.SaveAsync(saved with { Profile = new(Guid.NewGuid(), "test") }, saved, []));
            Check(question.Text == draft, "choosing a model preserves an unscoped draft");
            Enter(RawInputModifiers.None);
            Review();
            Check(calls == 0, "plain Enter requires approval");
            Click("AssistantReviewAccept");
            WaitUntil(() => calls == 1 && Find<SelectableTextBlock>("AssistantResponse").IsEffectivelyVisible,
                "Global answer without evidence");
            Check(service.Voice.Volume == 37 && !Find<Button>("QuickAskSources").IsEffectivelyVisible,
                "model text never changes settings or claims sources");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "ask-global-answer");
            Click("QuickAskNew");
            var quick = Find<QuickAskSurface>("QuickAsk");
            Check(Find<Button>("AssistantSubmit").Content as string == "Send" &&
                Find<TextBlock>("QuickAskTitle").Text!.Contains("AL"), "assistant header and Send button");
            question.Text = "Check my environment";
            Enter(RawInputModifiers.Control);
            WaitUntil(() => calls == 2 && string.IsNullOrEmpty(question.Text), "Ctrl+Enter sends Global once");
            Check(!dialogs.IsOpen && lastSent == "Check my environment", "direct send is question-only");
            VisualConsistencyChecks.Flush(window);
            var scroll = Find<ScrollViewer>("AssistantTranscript");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "al-terminal");
            var output = Find<SelectableTextBlock>("AssistantResponse");
            Check(output.Text == longAnswer && Math.Abs(quick.Bounds.Height - window.ClientSize.Height * .9) < 3 &&
                scroll.Bounds.Height > window.ClientSize.Height * .4 && scroll.Extent.Height > scroll.Viewport.Height,
                "large scrollable Global answer");
            var position = question.TranslatePoint(default, window);
            scroll.ScrollToEnd();
            VisualConsistencyChecks.Flush(window);
            var bottom = output.TranslatePoint(new Point(0, output.Bounds.Height), scroll);
            Check(scroll.Offset.Y > 0 && bottom is { Y: > 0 } && bottom.Value.Y <= scroll.Bounds.Height &&
                question.TranslatePoint(default, window) == position,
                "reading the end keeps the editor in place");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "al-terminal-end");
            Click("QuickAskNew");
            question.Text = "Use Send";
            Click("AssistantSubmit");
            WaitUntil(() => calls == 3 && !dialogs.IsOpen && lastSent == "Use Send", "Send button submits once");
            VisualConsistencyChecks.Flush(window);
            Check(scroll.Offset.Y == 0, "a new reply starts at the top");
            Click("QuickAskNew");
            if (VoiceProcess.Installed)
            {
                Click("AssistantVoice");
                WaitUntil(() => question.IsReadOnly && !string.IsNullOrWhiteSpace(question.Text), "Global voice draft");
                Enter(RawInputModifiers.Control);
                WaitUntil(() => calls == 4 && !question.IsReadOnly, "Ctrl+Enter submits the final voice text");
                Check(!dialogs.IsOpen && lastSent == source.Final, "no partial speech submitted");
                Click("QuickAskNew");
            }
            var beforeReview = calls;
            question.Text = "Review me";
            Enter(RawInputModifiers.None);
            Review();
            Check(calls == beforeReview, "direct send gives no ongoing permission");
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            WaitUntil(() => !dialogs.IsOpen && question.Text == "Review me",
                "close question review");
        }
        finally
        {
            panel.Answer = original;
            Wait(service.SaveVoiceAsync(voice, service.Voice));
            Wait(service.SaveAsync(saved, service.Options, []));
            question.Text = draft;
            question.Focus();
            VisualConsistencyChecks.Flush(window);
        }
    }
}
