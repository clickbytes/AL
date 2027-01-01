using System.Runtime.InteropServices;
using System.Text;

namespace AL.Desktop;

internal readonly record struct VoiceAdapter(string Name, long FreeMiB, long TotalMiB);

// Read only the driver's management interface. Loading CUDA itself belongs in the worker.
internal static partial class VoiceHardware
{
    private static readonly Lazy<nint> Device = new(Initialize);
    private static nint Initialize()
    {
        if (!OperatingSystem.IsWindows()) return 0;
        try
        {
            if (Init() != 0) return 0;
            return GetDevice(0, out var device) == 0 ? device : 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return 0;
        }
    }

    internal static unsafe VoiceAdapter? Read()
    {
        var device = Device.Value;
        if (device == 0) return null;
        try
        {
            Span<byte> name = stackalloc byte[128];
            name.Clear();
            fixed (byte* buffer = name)
            {
                if (GetName(device, buffer, (uint)name.Length) != 0 || GetMemory(device, out var memory) != 0)
                    return null;
                return new(Encoding.UTF8.GetString(name.TrimEnd((byte)0)), (long)(memory.Free >> 20), (long)(memory.Total >> 20));
            }
        }
        catch (EntryPointNotFoundException) { return null; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Memory { internal ulong Total, Free, Used; }

    [LibraryImport("nvml.dll", EntryPoint = "nvmlInit_v2")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int Init();

    [LibraryImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetDevice(uint index, out nint device);

    [LibraryImport("nvml.dll", EntryPoint = "nvmlDeviceGetName")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static unsafe partial int GetName(nint device, byte* name, uint size);

    [LibraryImport("nvml.dll", EntryPoint = "nvmlDeviceGetMemoryInfo")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetMemory(nint device, out Memory info);
}
