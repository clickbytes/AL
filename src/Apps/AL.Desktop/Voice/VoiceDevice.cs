namespace AL.Desktop;

internal enum VoiceDevice { Auto, CPU, GPU }

internal readonly record struct VoiceTimings(long CpuUs, long GpuUs)
{
    internal bool PreferGpu => GpuUs > 0 && CpuUs > 0 && GpuUs < CpuUs * .95;
    internal string Description => GpuUs > 0
        ? $"CPU {CpuUs / 1000.0:F1} ms · CUDA {GpuUs / 1000.0:F1} ms · Auto → {(PreferGpu ? "CUDA" : "CPU")}"
        : $"CPU {CpuUs / 1000.0:F1} ms";
}

internal static class VoiceDevices
{
    internal const int StartMiB = 3584;
    internal const int ReserveMiB = 1024;
    internal static VoiceDevice Select(AssistantVoiceOptions options, VoiceTimings? timings, VoiceAdapter? gpu,
        bool installed, bool resident, bool failed)
    {
        if (options.Device == VoiceDevice.CPU ||
            options.Device == VoiceDevice.Auto && timings?.PreferGpu != true) return VoiceDevice.CPU;
        if (installed && !failed && gpu?.FreeMiB >= (resident ? ReserveMiB : StartMiB)) return VoiceDevice.GPU;
        if (!MayUseCpu(options))
            throw new IOException("CUDA is unavailable or low on memory. Choose CPU or enable CPU fallback.");
        return VoiceDevice.CPU;
    }

    /// <summary>Only the choice of the GPU without a fallback keeps a recording off the CPU.</summary>
    internal static bool MayUseCpu(AssistantVoiceOptions options) =>
        options.Device != VoiceDevice.GPU || options.Fallback;
}
