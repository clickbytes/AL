using System.Runtime.InteropServices;

namespace AL.Desktop;

internal enum AssistantCue { Listening, Captured, Answer, Error }

internal static partial class AssistantVoiceCues
{
    private static readonly Lock Playback = new();
    private static int latest;

    internal static void Play(AssistantCue cue, int volume)
    {
        if (OperatingSystem.IsWindows()) Schedule(cue, volume, PlayWave, static play => Task.Run(play));
    }

    internal static void Schedule(AssistantCue cue, int volume, Action<byte[]> output, Action<Action> enqueue)
    {
        var id = Interlocked.Increment(ref latest);
        if (volume <= 0) return;
        var requested = Environment.TickCount64;
        enqueue(() =>
        {
            lock (Playback)
            {
                // A late ready cue can suggest the microphone is still listening after stop.
                if (id != Volatile.Read(ref latest) || Environment.TickCount64 - requested > 250) return;
                try { output(AssistantCueWave.Render(cue, volume)); }
                catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
                {
                    // Audio is optional. The editor still reports every state change.
                }
            }
        });
    }

    private static unsafe void PlayWave(byte[] wave)
    {
        const uint memory = 0x4, noDefault = 0x2, noStop = 0x10;
        // Synchronous playback on a worker keeps the buffer pinned until WinMM is done.
        // A missing device returns FALSE. Never fall back to a system alert.
        fixed (byte* data = wave) _ = PlaySoundW(data, 0, memory | noDefault | noStop);
    }

    [LibraryImport("winmm.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static unsafe partial int PlaySoundW(byte* sound, nint module, uint flags);
}
