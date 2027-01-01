using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class VoiceDeviceSettings : StackPanel
{
    private readonly ComboBox device = new()
    {
        Name = "VoiceDevice", Width = 104, ItemsSource = new[] { "Auto", "CPU", "GPU" }
    };
    private readonly CheckBox fallback = new()
    {
        Name = "VoiceFallback", Content = "Use CPU if the selected GPU cannot start"
    };
    private readonly Button run = WorkspaceButtonStyle.CreateAction("Run benchmark", WorkspaceButtonVariant.Secondary);
    private readonly TextBlock report = new() { Name = "VoiceBenchmarkResult", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock adapter = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock last = new() { Name = "VoiceLastBackend", TextWrapping = TextWrapping.Wrap };

    internal VoiceDeviceSettings(AssistantVoiceOptions options)
    {
        Spacing = 5;
        device.SelectedIndex = (int)options.Device;
        AutomationProperties.SetName(device, "STT processing device");
        fallback.IsChecked = options.Fallback;
        device.SelectionChanged += (_, _) => Update();
        run.Name = "VoiceBenchmark";
        run.IsEnabled = VoiceProcess.Installed;
        AutomationProperties.SetLiveSetting(report, AutomationLiveSetting.Polite);
        run.Click += (_, _) => _ = VoiceBenchmark.RunAsync();
        AttachedToVisualTree += (_, _) =>
        {
            VoiceBenchmark.Started += Watch;
            if (VoiceBenchmark.Busy) Watch(VoiceBenchmark.RunAsync());
        };
        DetachedFromVisualTree += (_, _) => VoiceBenchmark.Started -= Watch;
        Children.Add(new TextBlock { Text = "STT device · Ask AL and terminal", FontWeight = FontWeight.SemiBold });
        Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, Children = { device, run }
        });
        Children.Add(adapter);
        Children.Add(last);
        Children.Add(report);
        Children.Add(fallback);
        Update();
        report.Text = VoiceBenchmark.Cached?.Description ?? (VoiceBenchmark.Installed
            ? "Auto compares devices after your first recording. The benchmark never opens your microphone."
            : "Auto uses CPU until you install the optional CUDA package.");
    }

    private void Update()
    {
        fallback.IsVisible = Device == VoiceDevice.GPU;
        last.IsVisible = VoiceRuntime.LastBackend is not null;
        last.Text = $"Last recording · {VoiceRuntime.LastBackend}";
        var gpu = VoiceHardware.Read();
        adapter.Text = !VoiceProcess.Installed ? "Install the local STT package first." :
            gpu is null ? "NVIDIA CUDA unavailable. CPU recognition is available." :
            $"{gpu.Value.Name} · {gpu.Value.FreeMiB:N0} / {gpu.Value.TotalMiB:N0} MiB free" +
            (VoiceBenchmark.Installed ? "" : " · Optional CUDA package missing");
    }

    private void Watch(Task<VoiceResult> measurement) =>
        _ = UiCommand.RunAsync(() => ShowMeasurementAsync(measurement), "STT benchmark");

    private async Task ShowMeasurementAsync(Task<VoiceResult> measurement)
    {
        if (!run.IsEnabled) return;
        run.IsEnabled = false;
        using var feedback = OperationButtonState.Begin(run, "Measuring…");
        report.Text = "Comparing local STT performance · Microphone off for this test";
        try
        {
            var result = await measurement;
            report.Text = result.Description;
            Update();
        }
        finally { run.IsEnabled = true; }
    }

    internal VoiceDevice Device => (VoiceDevice)device.SelectedIndex;
    internal void FocusDevice() => device.Focus();
    internal bool Fallback => fallback.IsChecked == true;
}
