using AL.Desktop;
using static VoiceRig;

/// <summary>Recordings against a scripted worker: no microphone, no model and no process. The worker dies at every
/// step, and the audio that it had sent arrives at its replay.</summary>
internal static class VoiceRecordingChecks
{
    private static readonly byte[] First = Audio(1280, 1), Second = Audio(640, 101);

    internal static async Task RunAsync()
    {
        await CheckCompleteAsync();
        await CheckTimeLimitAsync();
        await CheckStartFailuresAsync();
        await CheckDeathWhileRecordingAsync();
        await CheckDeathAfterCaptureAsync();
        await CheckWorkerFallbackAsync();
        await CheckRefusedFallbackAsync();
        await CheckCancelAsync();
        await CheckColdAsync();
        Console.WriteLine("PASS STT recordings: previews, stop, time limit, a worker that dies at every step, " +
            "replay of every sample, CPU fallback, cancel and a model that is still loading");
    }

    private static async Task CheckCompleteAsync()
    {
        using var rig = VoiceRig.Cpu();
        var worker = rig.Expect(VoiceDevice.CPU);
        var take = rig.Record();
        worker.Say("ARMED cpu");
        await worker.HearAsync('R');
        worker.Say("LISTENING", "LEVEL 40", ScriptedWorker.Pcm(First), "PART 640  hello ");
        await take.PreviewedAsync();
        take.Stop();
        await worker.HearAsync(1);
        worker.Say(ScriptedWorker.Pcm(Second), "CAPTURED", "FINAL 960 hello world ");
        Check(await take.FinishAsync() == "hello world" && take is { Listened: 1, Captured: 1 }, "final text");
        Check(take.Levels is [40] && take.Previews is [{ Samples: 640, Text: "hello" }], "level and preview");
        Check(take.Source is { Backend: "CPU", Notice: null } && rig.Runtime.LastBackend == "CPU", "backend");
        Check(take.Source.Samples.Cleared && worker is { Stopped: false, Disposed: false }, "the worker stays warm");

        // The same worker records again, and this time the worker ends the clip itself.
        take = rig.Record();
        worker.Say("ARMED cpu");
        await worker.HearAsync('R');
        worker.Say("LISTENING", ScriptedWorker.Pcm(First), "CAPTURED", "FINAL 640 again");
        Check(await take.FinishAsync() == "again" && take.Captured == 1 && rig.Launches.Count == 1, "reuse");
        Check(take.Source.Samples.Cleared, "cleared after reuse");
        rig.Now += rig.Settings.Voice.IdleSeconds * 1000L;
        rig.Runtime.CheckIdle();
        Check(worker.Disposed, "idle eviction");
    }

    private static async Task CheckTimeLimitAsync()
    {
        using var rig = VoiceRig.Cpu();
        var worker = rig.Expect(VoiceDevice.CPU);
        var replay = rig.Expect(VoiceDevice.CPU);
        var take = rig.Record();
        worker.Say("ARMED cpu", "LISTENING");
        var block = Audio(1280, 7);
        var line = ScriptedWorker.Pcm(block);
        // One block more than fits: AL holds the 30 seconds of a recording and no more.
        worker.Say([.. Enumerable.Repeat(line, VoiceSamples.Capacity / block.Length + 1), "CAPTURED"]);
        replay.Say("ARMED cpu", "CAPTURED", "FINAL 480000 long");
        worker.Die();
        Check(await take.FinishAsync() == "long" && take.Source.Notice is null, "a full clip after CAPTURED");
        await replay.HearAsync('R');
        var audio = await replay.HearRestAsync();
        Check(audio.Length == VoiceSamples.Capacity && audio.AsSpan(audio.Length - block.Length).SequenceEqual(block),
            "the replay gets 30 seconds");
        Check(take.Source.Samples.Cleared, "cleared after the limit");
    }

    private static async Task CheckStartFailuresAsync()
    {
        using var rig = VoiceRig.Cpu();
        var worker = rig.Expect(VoiceDevice.CPU);
        var take = rig.Record();
        worker.Die();
        Check((await take.FailAsync()).Message == "Could not prepare the CPU speech model.", "dies before ARMED");
        Check(worker.Disposed && rig.Launches.Count == 1 && take.Source.Samples.Cleared, "nothing to replay");

        worker = rig.Expect(VoiceDevice.CPU);
        take = rig.Record();
        worker.Say("ARMED cpu");
        await worker.HearAsync('R');
        worker.Die();
        Check((await take.FailAsync()).Message.StartsWith("Check the default microphone", StringComparison.Ordinal),
            "dies before LISTENING");
        Check(rig.Launches.Count == 2 && take.Captured == 0 && take.Source.Samples.Cleared, "no replay of nothing");

        // A GPU that cannot start gives way to the CPU before the microphone opens.
        using var gpu = VoiceRig.Auto();
        var cuda = gpu.Expect(VoiceDevice.GPU);
        var cpu = gpu.Expect(VoiceDevice.CPU);
        take = gpu.Record();
        cpu.Say("ARMED cpu", "LISTENING", "CAPTURED", "FINAL 0 ");
        cuda.Die();
        Check(await take.FinishAsync() == "" && take.Source.Backend == "CPU fallback", "GPU start failure");
        Check(gpu.Launches is [{ Device: VoiceDevice.GPU, CpuFallback: true }, { Device: VoiceDevice.CPU }] &&
            !gpu.Runtime.AutoOnCpu, "a failed start is not a failed recording");

        using var only = new VoiceRig(new() { Device = VoiceDevice.GPU, Fallback = false });
        cuda = only.Expect(VoiceDevice.GPU);
        take = only.Record();
        cuda.Die();
        Check((await take.FailAsync()).Message == "Could not prepare the GPU speech model.", "GPU only");
        Check(only.Launches is [{ CpuFallback: false }], "GPU only starts without a CPU model");
    }

    private static async Task CheckDeathWhileRecordingAsync()
    {
        using var rig = VoiceRig.Auto();
        var cuda = rig.Expect(VoiceDevice.GPU);
        var replay = rig.Expect(VoiceDevice.CPU);
        replay.Say("ARMED cpu", "LEVEL 3", "PART 320 par", "CAPTURED", "FINAL 960 all of it");
        var take = rig.Record();
        cuda.Say("ARMED cuda", "LISTENING", ScriptedWorker.Pcm(First), "PART 640 part", ScriptedWorker.Pcm(Second));
        cuda.Die();
        Check(await take.FinishAsync() == "all of it", "the replay gives the text");
        await replay.HearAsync('R');
        Check((await replay.HearRestAsync()).SequenceEqual([.. First, .. Second]), "every sample that was sent");
        Check(take.Source.Notice == VoiceProcess.EndedEarly && take.Captured == 1, "ended early");
        Check(take.Source.Backend == "CPU fallback" && rig.Launches[1] is { Device: VoiceDevice.CPU, Replay: true },
            "a CPU replay");
        Check(take.Source.Samples.Cleared && cuda.Disposed && replay.Disposed, "cleared and closed");
        Check(rig.Runtime.AutoOnCpu, "Auto stays on the CPU");

        // A lost microphone is replayed too and says nothing about the GPU.
        using var unplugged = VoiceRig.Auto();
        cuda = unplugged.Expect(VoiceDevice.GPU);
        replay = unplugged.Expect(VoiceDevice.CPU);
        replay.Say("ARMED cpu", "CAPTURED", "FINAL 640 heard");
        take = unplugged.Record();
        cuda.Say("ARMED cuda", "LISTENING", ScriptedWorker.Pcm(First), "ERROR capture");
        Check(await take.FinishAsync() == "heard" && take.Source.Notice is not null && !unplugged.Runtime.AutoOnCpu,
            "a lost microphone");

        // A line that is not of the protocol ends the worker like a crash.
        using var broken = VoiceRig.Cpu();
        var worker = broken.Expect(VoiceDevice.CPU);
        replay = broken.Expect(VoiceDevice.CPU);
        replay.Say("ARMED cpu", "CAPTURED", "FINAL 640 kept");
        take = broken.Record();
        worker.Say("ARMED cpu", "LISTENING", ScriptedWorker.Pcm(First), "PART many words");
        Check(await take.FinishAsync() == "kept" && take.Source.Notice is not null && worker.Disposed, "broken line");
        await replay.HearAsync('R');
        Check((await replay.HearRestAsync()).SequenceEqual(First) && take.Source.Samples.Cleared, "broken replay");

        // When the replay fails as well, the failure of the recording is the one to show.
        worker = broken.Expect(VoiceDevice.CPU);
        replay = broken.Expect(VoiceDevice.CPU);
        take = broken.Record();
        replay.Die();
        worker.Say("ARMED cpu", "LISTENING", ScriptedWorker.Pcm(First));
        worker.Die();
        Check((await take.FailAsync()).Message == "Recording was interrupted. Check the microphone.", "no replay");
        Check(take.Source.Samples.Cleared, "cleared after a failed replay");
    }

    private static async Task CheckDeathAfterCaptureAsync()
    {
        using var rig = VoiceRig.Cpu();
        var worker = rig.Expect(VoiceDevice.CPU);
        var replay = rig.Expect(VoiceDevice.CPU);
        replay.Say("ARMED cpu", "CAPTURED", "FINAL 960 whole");
        var take = rig.Record();
        worker.Say("ARMED cpu", "LISTENING", ScriptedWorker.Pcm(First), ScriptedWorker.Pcm(Second), "CAPTURED");
        worker.Die();
        Check(await take.FinishAsync() == "whole" && take.Source.Notice is null && take.Captured == 1,
            "dies after CAPTURED");
        await replay.HearAsync('R');
        Check((await replay.HearRestAsync()).SequenceEqual([.. First, .. Second]), "the whole clip");
        Check(take.Source.Samples.Cleared, "cleared after CAPTURED");
    }

    private static async Task CheckWorkerFallbackAsync()
    {
        using var rig = VoiceRig.Auto();
        var cuda = rig.Expect(VoiceDevice.GPU);
        var take = rig.Record();
        cuda.Say("ARMED cuda", "LISTENING", ScriptedWorker.Pcm(First), "FALLBACK cpu", "PART 640 on",
            "CAPTURED", "FINAL 640 on the CPU");
        Check(await take.FinishAsync() == "on the CPU" && take.Source.Notice is null, "FALLBACK");
        Check(take.Source.Backend == "CPU fallback" && rig.Runtime.LastBackend == "CPU fallback", "fallback backend");
        Check(cuda.Disposed && rig.Runtime.AutoOnCpu && take.Source.Samples.Cleared, "the GPU worker is not kept");
        var cpu = rig.Expect(VoiceDevice.CPU);
        take = rig.Record();
        cpu.Say("ARMED cpu", "LISTENING", "CAPTURED", "FINAL 0 ");
        await take.FinishAsync();
        Check(rig.Launches is [_, { Device: VoiceDevice.CPU }], "the next recording is on the CPU");
    }

    private static async Task CheckRefusedFallbackAsync()
    {
        using var rig = new VoiceRig(new() { Device = VoiceDevice.GPU, Fallback = false });
        var cuda = rig.Expect(VoiceDevice.GPU);
        var take = rig.Record();
        cuda.Say("ARMED cuda", "LISTENING", ScriptedWorker.Pcm(First));
        cuda.Die();
        Check((await take.FailAsync()).Message == "Recording was interrupted. Check the microphone.", "GPU only");
        Check(rig.Launches.Count == 1 && take.Source.Samples.Cleared, "GPU only has no replay");
    }

    private static async Task CheckCancelAsync()
    {
        using var rig = VoiceRig.Cpu();
        var worker = rig.Expect(VoiceDevice.CPU);
        var take = rig.Record();
        worker.Say("ARMED cpu", "LISTENING", ScriptedWorker.Pcm(First));
        await take.ListeningAsync();
        take.Cancel();
        Check(await take.FailAsync() is OperationCanceledException, "cancel");
        // Disposing a worker ends its process.
        Check(worker.Disposed && take.Source.Samples.Cleared && rig.Launches.Count == 1,
            "a cancelled recording is gone and is not replayed");
    }

    private static async Task CheckColdAsync()
    {
        const string loading = "The speech model is still loading. Hold the key again in a moment.";
        using var rig = new VoiceRig(new() { Device = VoiceDevice.CPU, Warm = false });
        var worker = rig.Expect(VoiceDevice.CPU);
        var take = rig.Record();
        take.Stop();
        Check((await take.FailAsync()).Message == loading && take.Source.Samples.Cleared, "released before ARMED");
        Check(worker is { Stopped: false, Disposed: false }, "the model goes on loading, warm or not");

        take = rig.Record();
        worker.Say("ARMED cpu");
        await worker.HearAsync('R');
        take.Stop();
        Check((await take.FailAsync()).Message == loading && take.Listened == 0, "released before LISTENING");
        await worker.HearAsync(1);
        Check(worker is { Stopped: false, Disposed: false } && rig.Launches.Count == 1, "the worker is kept");

        // What is left of the abandoned clip is skipped, and its words do not reach the next one.
        take = rig.Record();
        worker.Say("LISTENING", ScriptedWorker.Pcm(First), "CAPTURED", "FINAL 640 abandoned", "ARMED cpu",
            "LISTENING", "CAPTURED", "FINAL 0 mine");
        Check(await take.FinishAsync() == "mine" && take.Levels.Count == 0 && rig.Launches.Count == 1, "next clip");
        Check(worker.Disposed && take.Source.Samples.Cleared, "no worker is kept after a clip without warm models");
    }

    private static byte[] Audio(int length, int seed) =>
        [.. Enumerable.Range(0, length).Select(i => (byte)(i * 31 + seed))];

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("STT recording: " + stage);
    }
}
