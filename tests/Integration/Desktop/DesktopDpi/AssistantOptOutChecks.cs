using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static AssistantInteraction;
using static SubstituteSessionHost;

internal static class AssistantOptOutChecks
{
    internal static void Run(TerminalWindow window, AssistantService service, AssistantPanel panel, TextBox question,
        VoiceChecks.Speech source)
    {
        T Find<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        var original = window.settings.Current;
        var saved = service.Options;
        var draft = question.Text;
        var peer = new TerminalWindow(diagnostic: true, workspace: WorkspaceContext.Create(), services: window.Services);
        var quick = Find<QuickAskSurface>("QuickAsk");
        var dialogs = AlDialogHost.For(window);
        var calls = 0;
        var pending = new TaskCompletionSource<AskAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken request = default;
        var answer = panel.Answer;
        panel.Answer = (permit, token) =>
        {
            calls++;
            request = token;
            return pending.Task;
        };
        try
        {
            Wait(service.SaveAsync(saved with { Profile = new(Guid.NewGuid(), "test") }, saved, []));
            peer.Show();
            WaitUntil(() => !peer.BlocksTerminalInput, "second window ready");
            window.Activate();
            question.Focus();
            Flush();
            if (VoiceProcess.Installed)
            {
                foreach (var phase in new[] { "startup", "listening", "decoding" })
                {
                    question.Text = "keep my words";
                    var starts = source.Starts;
                    if (phase == "startup") source.Ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    if (phase == "decoding") source.Delay = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    Click("AssistantVoice");
                    WaitUntil(() => question.IsReadOnly && source.Starts == starts + 1, phase);
                    if (phase == "decoding")
                    {
                        Enter(RawInputModifiers.Control);
                        WaitUntil(() => Find<TextBlock>("AskVoiceState").Text!.Contains("Transcribing"), phase);
                    }
                    Apply(DesktopFeature.Stt, false);
                    Check(!question.IsReadOnly && question.Text == "keep my words" &&
                        !Find<Button>("AssistantVoice").IsEffectivelyVisible && quick.BorderThickness.Left == 1,
                        $"disabling STT during {phase} returns the typed draft and clears the recording border");
                    Apply(DesktopFeature.Stt, true);
                    source.Ready?.TrySetResult();
                    source.Delay?.TrySetResult();
                    source.Ready = source.Delay = null;
                    source.Preview?.Invoke(new(32000, "late"));
                    Flush();
                    Check(!question.IsReadOnly && question.Text == "keep my words" && source.Starts == starts + 1 &&
                        calls == 0, $"no late speech or send after re-enabling STT during {phase}");
                }
            }

            var before = source.Starts;
            var volume = service.Voice.Volume;
            question.Text = volume == 42 ? "/volume 41" : "/volume 42";
            Click("AssistantSubmit");
            WaitUntil(() => dialogs.IsOpen, "local settings review");
            Apply(DesktopFeature.Stt, false);
            Check(!dialogs.IsOpen && service.Voice.Volume == volume, "opt-out withdraws the settings approval");
            Apply(DesktopFeature.Stt, true);

            question.Text = "question to review";
            Enter(RawInputModifiers.None);
            WaitUntil(() => dialogs.IsOpen, "review in first window");
            Apply(DesktopFeature.AskAl, false);
            Check(!dialogs.IsOpen && !quick.IsVisible && calls == 0, "opt-out withdraws review and closes popup");
            Wait(service.Closed);
            Apply(DesktopFeature.AskAl, true);
            WaitUntil(() => service.Ready, "assistant restored");
            Wait(window.AssistantUi.OpenAssistantAsync());
            Flush();
            Check(question.Text == "question to review" && source.Starts == before, "restored draft stays unsent");

            question.Text = "awaiting provider";
            Click("AssistantSubmit");
            WaitUntil(() => calls == 1, "provider request");
            Apply(DesktopFeature.AskAl, false);
            Wait(service.Closed);
            Check(request.IsCancellationRequested, "pending provider cancelled on opt-out");
            Apply(DesktopFeature.AskAl, true);
            WaitUntil(() => service.Ready, "assistant restored after request");
            pending.SetResult(new("late provider reply", []));
            Wait(window.AssistantUi.OpenAssistantAsync());
            WaitUntil(() => Find<Button>("AssistantSubmit").Content as string == "Send", "late provider completed");
            Check(question.Text == "awaiting provider" && calls == 1 && source.Starts == before &&
                !Find<SelectableTextBlock>("AssistantResponse").IsEffectivelyVisible,
                "no reply, consent or automatic recording after re-enable");
            Click("QuickAskSettings");
            WaitUntil(() => dialogs.IsOpen, "settings in first window");
            Apply(DesktopFeature.AskAl, false);
            Check(!dialogs.IsOpen, "close stale settings on opt-out");
            Wait(service.Closed);
            Apply(DesktopFeature.AskAl, true);
            WaitUntil(() => service.Ready, "assistant restored after settings");
            Wait(window.AssistantUi.OpenAssistantAsync());
            Flush();
        }
        finally
        {
            pending.TrySetCanceled();
            panel.Answer = answer;
            source.Ready = source.Delay = null;
            peer.Services.Preferences.Publish(original);
            Wait(peer.CloseForRestoreRollbackAsync());
            Wait(service.SaveAsync(saved, service.Options, []));
            question.Text = draft;
            window.Activate();
            question.Focus();
            Flush();
        }

        void Flush() => VisualConsistencyChecks.Flush(window);
        void Apply(DesktopFeature feature, bool enabled)
        {
            var next = original.Features.With(feature, enabled);
            peer.Services.Preferences.Publish(original with { Features = next });
            Flush();
            Check(window.settings.Current.Features == next && peer.settings.Current.Features == next,
                $"both windows applied {feature}={enabled}");
        }

        void Click(string name)
        {
            var button = Find<Button>(name);
            Check(button.IsEffectivelyVisible && button.IsEnabled, "enabled " + name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush();
        }

        void Enter(RawInputModifiers modifiers)
        {
            question.Focus();
            window.KeyPress(Key.Enter, modifiers, PhysicalKey.Enter, "");
            window.KeyRelease(Key.Enter, modifiers, PhysicalKey.Enter, "");
            Flush();
        }
    }
}
