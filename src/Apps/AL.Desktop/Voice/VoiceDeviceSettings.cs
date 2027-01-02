using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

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
    private readonly TextBlock failed = new()
    {
        Name = "VoiceGpuFailed", TextWrapping = TextWrapping.Wrap,
        Text = "Auto uses the CPU: the GPU failed during a recording. " +
            "Change the device, run the benchmark or restart AL."
    };

    private readonly VoiceServices devices;

    internal VoiceDeviceSettings(AssistantVoiceOptions options, VoiceServices devices)
    {
        this.devices = devices;
        Spacing = 5;
        device.SelectedIndex = (int)options.Device;
        AutomationProperties.SetName(device, "STT processing device");
        fallback.IsChecked = options.Fallback;
        device.SelectionChanged += (_, _) => Update();
        run.Name = "VoiceBenchmark";
        run.IsEnabled = VoiceProcess.Installed;
        AutomationProperties.SetLiveSetting(report, AutomationLiveSetting.Polite);
        var benchmark = devices.Benchmark;
        run.Click += (_, _) => _ = benchmark.RunAsync();
        AttachedToVisualTree += (_, _) =>
        {
            benchmark.Started += Watch;
            if (benchmark.Busy) Watch(benchmark.RunAsync());
        };
        DetachedFromVisualTree += (_, _) => benchmark.Started -= Watch;
        Children.Add(new TextBlock { Text = "STT device · Ask AL and terminal", FontWeight = FontWeight.SemiBold });
        Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, Children = { device, run }
        });
        Children.Add(adapter);
        Children.Add(last);
        Children.Add(failed);
        Children.Add(report);
        Children.Add(fallback);
        Update();
        report.Text = benchmark.Cached?.Description ?? (benchmark.Installed
            ? "Auto compares devices after your first recording. The benchmark never opens your microphone."
            : "Auto uses CPU until you install the optional CUDA package.");
    }

    private void Update()
    {
        fallback.IsVisible = Device == VoiceDevice.GPU;
        var runtime = devices.Runtime;
        last.IsVisible = runtime.LastBackend is not null;
        last.Text = $"Last recording · {runtime.LastBackend}";
        failed.IsVisible = Device == VoiceDevice.Auto && runtime.AutoOnCpu;
        var gpu = VoiceHardware.Read();
        adapter.Text = !VoiceProcess.Installed ? "Install the local STT package first." :
            gpu is null ? "NVIDIA CUDA unavailable. CPU recognition is available." :
            $"{gpu.Value.Name} · {gpu.Value.FreeMiB:N0} / {gpu.Value.TotalMiB:N0} MiB free" +
            (devices.Benchmark.Installed ? "" : " · Optional CUDA package missing");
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
            if (!this.IsAttachedToVisualTree()) return;
            report.Text = result.Description;
            Update();
        }
        finally { run.IsEnabled = true; }
    }

    internal VoiceDevice Device => (VoiceDevice)device.SelectedIndex;
    internal void FocusDevice() => device.Focus();
    internal bool Fallback => fallback.IsChecked == true;
}
