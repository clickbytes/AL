using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AL.Desktop;

/// <summary>With Ask AL disabled, edit just the local transcription device.</summary>
internal static class SpeechDeviceDialog
{
    internal static Task<bool> ShowAsync(IDialogs dialogs, AssistantService service, VoiceServices devices,
        Func<bool> current, Func<Window, Action, Task<bool>> show)
    {
        var original = service.Voice;
        var hardware = new VoiceDeviceSettings(original, devices);
        var status = new TextBlock { Name = "AssistantSaveFeedback", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var cancel = WorkspaceButtonStyle.CreateAction("Cancel", WorkspaceButtonVariant.Secondary);
        var save = WorkspaceButtonStyle.CreateAction("Save", WorkspaceButtonVariant.Primary);
        save.Name = "SaveAssistantSettings";
        var dialog = new Window { Title = "STT device", Width = 530, Height = 410 };
        cancel.IsCancel = true;
        cancel.Click += (_, _) => dialogs.Close(dialog);
        save.Click += (_, _) => _ = UiCommand.RunAsync(SubmitAsync, dialog.Title!);
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { cancel, save }
        };
        var footer = new StackPanel { Spacing = 6, Children = { status, actions } };
        DockPanel.SetDock(footer, Dock.Bottom);
        dialog.Content = new DockPanel
        {
            Margin = new Thickness(16), Children = { footer, new ScrollViewer { Content = hardware } }
        };
        return show(dialog, hardware.FocusDevice);

        async Task SubmitAsync()
        {
            save.IsEnabled = false;
            status.Text = "Saving…";
            try
            {
                var next = original with { Device = hardware.Device, Fallback = hardware.Fallback };
                if (current() && await service.SaveVoiceAsync(next, original)) dialogs.Close(dialog, true);
                else status.Text = "Settings changed in another window. Reopen this dialog.";
            }
            catch (Exception e) when (AssistantOptions.Expected(e))
            {
                status.Text = "Could not save the STT device. Check the available disk space.";
            }
            finally { save.IsEnabled = true; }
        }
    }
}
