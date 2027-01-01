using AL.Desktop;

internal static class VoiceDeviceChecks
{
    internal static void Run()
    {
        var auto = new AssistantVoiceOptions();
        var gpu = auto with { Device = VoiceDevice.GPU };
        var cpu = auto with { Device = VoiceDevice.CPU };
        var quick = new VoiceTimings(125000, 22000);
        VoiceDevice Select(AssistantVoiceOptions options, VoiceTimings? times, int free = 5000,
            bool installed = true, bool resident = false, bool failed = false) =>
            VoiceDevices.Select(options, times, new("Test", free, 8192), installed, resident, failed);
        void Check(bool ok)
        {
            if (!ok) throw new InvalidOperationException("Unexpected STT device choice.");
        }
        Check(Select(auto, null) == VoiceDevice.CPU && Select(auto, quick) == VoiceDevice.GPU);
        Check(Select(auto, new(100, 98)) == VoiceDevice.CPU && Select(auto, new(100, 101)) == VoiceDevice.CPU);
        Check(Select(cpu, quick) == VoiceDevice.CPU && Select(gpu, null) == VoiceDevice.GPU);
        Check(Select(gpu, quick, installed: false) == VoiceDevice.CPU);
        Check(Select(auto, quick, failed: true) == VoiceDevice.CPU);
        Check(Select(gpu, quick, 2000) == VoiceDevice.CPU && Select(gpu, quick, 2000, resident: true) == VoiceDevice.GPU);
        Check(Select(auto, quick, 900, resident: true) == VoiceDevice.CPU);
        Check(VoiceDevices.Select(gpu, quick, null, true, false, false) == VoiceDevice.CPU);
        try { Select(gpu with { Fallback = false }, quick, installed: false); Check(false); }
        catch (IOException) { }
        Check(!(gpu with { IdleSeconds = 1200 }).Valid && !(gpu with { Device = (VoiceDevice)99 }).Valid);
        Console.WriteLine("PASS voice auto selection, explicit device, fallback, memory pressure and preferences");
    }
}
