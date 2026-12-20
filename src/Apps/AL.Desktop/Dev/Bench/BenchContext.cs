using System.Diagnostics;

namespace AL.Desktop;

// What every benchmark phase shares for one run.
internal sealed class BenchContext(DevTerminal terminal, BenchProfile profile, Guid runId, IProgress<string>? progress,
    ScreenWatcher screen)
{
    internal DevTerminal Terminal { get; } = terminal;
    internal BenchProfile Profile { get; } = profile;
    internal Guid RunId { get; } = runId;
    internal ScreenWatcher Screen { get; } = screen;
    internal DevShell Shell => Terminal.Shell;
    internal Stopwatch Clock { get; } = Stopwatch.StartNew();
    internal TimeSpan Duration => BenchProfiles.Duration(Profile);

    // First eight hex digits of the run id; short enough to keep typed commands compact.
    internal string Tag { get; } = runId.ToString("N")[..8];

    internal void Report(string message) => progress?.Report(message);

    internal int ByProfile(int quick, int standard, int soak) => Profile switch
    {
        BenchProfile.Quick => quick,
        BenchProfile.Standard => standard,
        _ => soak
    };
}
