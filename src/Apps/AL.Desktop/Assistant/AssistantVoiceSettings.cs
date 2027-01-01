using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class AssistantVoiceSettings : StackPanel
{
    private readonly CheckBox listen = Toggle("ListenOnOpen", "Start listening when I open an empty Ask AL popup");
    private readonly CheckBox sounds = Toggle("Sounds", "Play short voice cues");
    private readonly CheckBox pause = Toggle("EndOnPause", "Finish hands-free speech after a pause");
    private readonly CheckBox send = Toggle("AutoSubmit", "Ask automatically after a pause in hands-free mode");
    private readonly CheckBox warm = Toggle("Warm", "Keep the model ready between recordings");
    private readonly ComboBox delay, volume, silence, idle;
    private readonly VoiceDeviceSettings hardware;
    private readonly TextBlock sharing = new() { Name = "AskVoiceSharing", TextWrapping = TextWrapping.Wrap };
    internal void FocusDevice() => hardware.FocusDevice();

    internal AssistantVoiceSettings(AssistantVoiceOptions options, VoiceServices devices)
    {
        Spacing = 3;
        hardware = new(options, devices);
        Children.Add(hardware);
        Add(warm, options.Warm);
        idle = Choice("Idle", "Release after inactivity (seconds)", [15, 30, 60, 120, 300, 600], options.IdleSeconds);
        warm.IsCheckedChanged += (_, _) => Update();
        Children.Add(new TextBlock
        {
            Text = VoiceProcess.Installed
                ? "Open Ask AL to talk when listening on open is enabled. Hold and release to keep a draft."
                : "Install the local STT package to use the microphone. You can still type questions.",
            TextWrapping = TextWrapping.Wrap
        });
        delay = Choice("Hold", "Hold to talk (ms)", [300, 500, 750, 1000, 1500], options.HoldMs);
        Add(listen, options.ListenOnOpen);
        Add(sounds, options.Sounds);
        volume = Choice("Volume", "Cue volume (%)", [0, 10, 25, 50, 75, 100], options.Volume);
        Add(pause, options.EndOnPause);
        silence = Choice("Pause", "Pause after speech (ms)", [800, 1000, 1500, 2000, 2500, 3000], options.PauseMs);
        Add(send, options.AutoSubmit);
        Children.Add(sharing);
        sounds.IsCheckedChanged += (_, _) => Update();
        pause.IsCheckedChanged += (_, _) => Update();
        Update();
    }

    /// <summary>Says what goes without a preview to the account that saving would select.</summary>
    internal void ShowProvider(string? provider) => sharing.Text = SharingPolicy.WithoutPreview(provider);

    private static CheckBox Toggle(string name, string label) =>
        new() { Name = "AskVoice" + name, Content = label };

    private void Add(CheckBox box, bool value)
    {
        box.IsChecked = value;
        Children.Add(box);
    }

    private ComboBox Choice(string name, string label, int[] choices, int current)
    {
        var box = new ComboBox
        {
            Name = "AskVoice" + name, ItemsSource = choices.Append(current).Distinct().Order().ToArray(),
            SelectedItem = current, Width = 100
        };
        AutomationProperties.SetName(box, label);
        Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }, box }
        });
        return box;
    }

    private void Update()
    {
        idle.IsEnabled = warm.IsChecked == true;
        volume.IsEnabled = sounds.IsChecked == true;
        silence.IsEnabled = send.IsEnabled = pause.IsChecked == true;
        if (!send.IsEnabled) send.IsChecked = false;
    }

    internal AssistantVoiceOptions Read() => new()
    {
        HoldMs = (int)delay.SelectedItem!, ListenOnOpen = listen.IsChecked == true,
        Sounds = sounds.IsChecked == true, Volume = (int)volume.SelectedItem!,
        EndOnPause = pause.IsChecked == true, PauseMs = (int)silence.SelectedItem!,
        AutoSubmit = send.IsChecked == true, Warm = warm.IsChecked == true, Device = hardware.Device,
        Fallback = hardware.Fallback, IdleSeconds = (int)idle.SelectedItem!
    };
}
