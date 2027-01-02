using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static AssistantInteraction;
using static SubstituteSessionHost;

internal static class AssistantGlobalChecks
{
    internal static void Run(TerminalWindow window, AssistantService service, TextBox question)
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
        var saved = service.Options;
        var voice = service.Voice;
        var draft = question.Text;
        var original = panel.Answer;
        var calls = 0;
        panel.Answer = (permit, _) =>
        {
            Check(permit.IsGlobal && permit.Sources.IsEmpty && !permit.NeedsPreview, "only a reviewed Global question");
            calls++;
            return Task.FromResult(new AskAnswer("/volume 93", []));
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
            Click("AssistantSubmit");
            Review();
            Check(calls == 0, "a question without projects also needs consent");
            Click("AssistantReviewAccept");
            WaitUntil(() => calls == 1 && Find<SelectableTextBlock>("AssistantResponse").IsEffectivelyVisible,
                "Global answer without evidence");
            Check(service.Voice.Volume == 37 && !Find<Button>("QuickAskSources").IsEffectivelyVisible,
                "model text never changes settings or claims sources");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "ask-global-answer");
            Click("QuickAskNew");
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
