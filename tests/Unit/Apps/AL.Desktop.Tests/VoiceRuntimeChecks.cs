using AL.Desktop;

/// <summary>Which device the next recording gets after the GPU failed.</summary>
internal static class VoiceRuntimeChecks
{
    internal static void Run()
    {
        using var rig = VoiceRig.Auto();
        var runtime = rig.Runtime;
        Check(Next(rig, VoiceDevice.GPU) && !runtime.AutoOnCpu, "Auto takes the faster GPU");

        runtime.FailedStart();
        Check(Next(rig, VoiceDevice.CPU), "a GPU that did not start rests");
        rig.Now += 60_000;
        Check(Next(rig, VoiceDevice.GPU), "and gets another chance after a minute");

        runtime.FailedRecording();
        rig.Now += 3_600_000;
        Check(runtime.AutoOnCpu && Next(rig, VoiceDevice.CPU), "after a failed recording Auto stays on the CPU");

        // The device is changed: AL clears the runtime after it saved the setting.
        rig.Settings.Voice = rig.Settings.Voice with { Device = VoiceDevice.GPU };
        runtime.Clear();
        Check(Next(rig, VoiceDevice.GPU) && !runtime.AutoOnCpu, "the chosen GPU is tried again");
        rig.Settings.Voice = rig.Settings.Voice with { Device = VoiceDevice.Auto };
        runtime.Clear();
        Check(!runtime.AutoOnCpu && Next(rig, VoiceDevice.GPU), "and so is Auto after the change");

        runtime.FailedRecording();
        rig.Benchmark.Succeed();
        Check(!runtime.AutoOnCpu && Next(rig, VoiceDevice.GPU), "a new measurement lifts it");

        var idle = rig.Expect(VoiceDevice.GPU);
        runtime.Prepare();
        rig.Benchmark.Start();
        Check(idle.Disposed, "a measurement frees the GPU first");
        var late = rig.Expect(VoiceDevice.CPU);
        runtime.Dispose();
        runtime.CheckIdle();
        runtime.Return(late, rig.Settings.Voice);
        Check(late.Disposed, "a late recording cannot restart a disposed worker pool");
        Console.WriteLine("PASS STT device after a GPU failure: a pause after a failed start, CPU after a failed " +
            "recording until the device changes or is measured again");
    }

    private static bool Next(VoiceRig rig, VoiceDevice device)
    {
        var expected = rig.Expect(device);
        var worker = rig.Runtime.Take(rig.Settings.Voice);
        worker.Dispose();
        return worker == expected;
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("STT device: " + stage);
    }
}
