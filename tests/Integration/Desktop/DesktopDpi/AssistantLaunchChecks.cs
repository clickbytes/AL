using AL.Desktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using static AssistantInteraction;
using static SubstituteSessionHost;

internal static class AssistantLaunchChecks
{
    // Use real pointer routing. Raising Click directly misses overlays and focus loss during STT.
    internal static void Run(TerminalWindow window, AssistantService service, VoiceChecks.Speech source)
    {
        T Find<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        void Pointer(string name)
        {
            VisualConsistencyChecks.Flush(window);
            var button = Find<Button>(name);
            var point = PointAt(window, button);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            VisualConsistencyChecks.Flush(window);
        }
        void Escape()
        {
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            VisualConsistencyChecks.Flush(window);
        }

        Check(service.Voice.ListenOnOpen && !service.Voice.AutoSubmit, "default open listens without sending");
        var quick = Find<QuickAskSurface>("QuickAsk");
        var appearance = AppearanceResolver.Resolve(TerminalTheme.Carbon, new AppearanceChoices(null, null, false),
            DesktopFontCatalog.Installed.UiFamilies, DesktopFontCatalog.Installed.TerminalFamilies);
        quick.ApplyAppearance(appearance);
        double startedAt = 0;
        quick.PropertyChanged += (_, e) =>
        {
            if (e.Property == Visual.RenderTransformProperty && quick.RenderTransform is TranslateTransform slide)
                startedAt = slide.Y;
        };
        window.Terminal.Focus();
        const RawInputModifiers chord = RawInputModifiers.Control | RawInputModifiers.Meta;
        window.KeyPress(Key.R, chord, PhysicalKey.R, "");
        window.KeyRelease(Key.R, chord, PhysicalKey.R, "");
        VisualConsistencyChecks.Flush(window);
        var question = Find<TextBox>("AssistantQuestion");
        Check(quick.IsEffectivelyVisible && startedAt > 50,
            $"a single tap brings the popup from below (visible={quick.IsEffectivelyVisible}, Y={startedAt}, reduced={appearance.ReducedEffects})");
        WaitForPopup(window, quick);
        Check(question.IsFocused, "keyboard targets the popup");
        if (VoiceProcess.Installed)
        {
            Check(source.Starts == 1 && question.IsReadOnly,
                $"one tap starts one hands-free clip (starts={source.Starts}, cancelled={source.Cancelled}, stop={source.StopRequest?.IsCompleted}, status={Find<TextBlock>("AssistantStatus").Text})");
            Check(Find<WrapPanel>("AskRecording").IsEffectivelyVisible &&
                !Find<Button>("AssistantSetup").IsEffectivelyVisible && !string.IsNullOrEmpty(question.Text),
                "voice input takes precedence over first-use project setup");
            Escape();
            WaitUntil(() => !question.IsReadOnly, "cancel before dismissing");
            WaitForPopup(window, quick);
            Check(string.IsNullOrEmpty(question.Text) && Find<Button>("AssistantSetup").IsEffectivelyVisible,
                "cancel restores an empty draft and project setup");
        }
        else
        {
            Pointer("AssistantSubmit");
            Check(Find<TextBlock>("AskInputHint").IsEffectivelyVisible && question.IsFocused,
                "missing speech tools still offer text input");
        }
        Escape();
        Check(!quick.IsVisible, "dismiss shortcut popup");
        Pointer("QuickAskLauncher");
        Check(quick.IsVisible, "status launcher opens the floating window");
        WaitForPopup(window, quick);
        if (VoiceProcess.Installed)
        {
            Check(source.Starts == 2 && question.IsReadOnly,
                $"launcher listens on an empty draft (starts={source.Starts}, stop={source.StopRequest?.IsCompleted}, status={Find<TextBlock>("AssistantStatus").Text})");
            Pointer("AssistantSubmit");
            WaitUntil(() => !question.IsReadOnly, "Ask ends capture");
            Check(question.Text == source.Final, "Ask uses the final transcript");
            WaitUntil(() => AlDialogHost.For(window).IsOpen, "first spoken question opens project selection");
            Escape();
            WaitUntil(() => !AlDialogHost.For(window).IsOpen, "cancel project selection");
            question.Text = "";
        }
        Pointer("AssistantSubmit");
        var hint = Find<TextBlock>("AskInputHint");
        Check(hint.IsEffectivelyVisible, $"empty Ask explains the next step (visible={hint.IsVisible}, " +
            $"focused={question.IsFocused}, empty={string.IsNullOrEmpty(question.Text)}, popup={quick.IsVisible})");
        Pointer("QuickAskLauncher");
        Check(!quick.IsVisible, "launcher stays clickable above the popup layer");
        // Leave the launcher before exercising other tools with the keyboard.
        window.MouseMove(new Point(120, 120));
    }
}
